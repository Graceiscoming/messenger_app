// ============================================================================
// MessageService.cs — Domain Service จัดการข้อความทั้งหมด (UC-06, UC-07, UC-08, UC-13, UC-14)
// ครอบคลุม: ส่งข้อความ/รูป/Sticker (+ reply) ใน transaction, โหลดประวัติแบบ cursor (beforeId),
//           Unsend ภายใน 24 ชม. + ลบไฟล์/reaction/ปักหมุด, ค้นหาข้อความ และใส่/ลบ Reaction
// ============================================================================
using Messenger.Domain.Abstractions;
using Messenger.Domain.Dtos;
using Messenger.Domain.Entities;
using Messenger.Domain.Enums;
using Messenger.Domain.Exceptions;
using Microsoft.Extensions.Options;
using DomainOptions = Messenger.Domain.Options;

namespace Messenger.Domain.Services;

internal sealed class MessageService(
    IConversationRepository conversations,
    IMessageRepository messages,
    IUserRepository users,
    IStickerRepository stickers,
    IAttachmentRepository attachments,
    IUserBlockRepository blocks,
    IFriendService friends,
    IFileStorageService files,
    IRealtimeNotifier notifier,
    IUnitOfWork uow,
    IClock clock,
    IOptions<DomainOptions.ChatOptions> chat,
    ConversationDtoBuilder dtos) : IMessageService
{
    private const int MaxPageSize = 100;
    private const int MaxSearchResults = 50;
    private const int MaxSearchLength = 100;

    public Task<MessageDto> SendAsync(Guid me, Guid conversationId, SendMessageDto dto, CancellationToken ct = default)
        => SendCoreAsync(me, conversationId, dto, null, ct);

    public Task<MessageDto> SendNoteReplyAsync(Guid me, Guid conversationId, string? content, string noteContent,
        CancellationToken ct = default)
        => SendCoreAsync(me, conversationId, new SendMessageDto(MessageType.Text, content, null, null, null), noteContent, ct);

    // ขั้นตอนส่งข้อความหลัก: ตรวจสิทธิ์เขียน (BR-2/BR-5) → ตรวจ reply → ตรวจเนื้อหาตามชนิด (Text/Image/Sticker)
    // → บันทึกข้อความ + อัปเดต last_message_id ใน Transaction เดียวกัน → หลัง commit ค่อย broadcast MessageReceived
    private async Task<MessageDto> SendCoreAsync(Guid me, Guid conversationId, SendMessageDto dto, string? noteContent,
        CancellationToken ct)
    {
        var conversation = await conversations.FindByIdWithMembersAsync(conversationId, ct)
                           ?? throw new NotFoundException("Conversation not found.");
        await EnsureCanWriteAsync(conversation, me, ct);

        var sender = await users.FindByIdAsync(me, ct) ?? throw new NotFoundException("User not found.");
        var now = clock.UtcNow;

        Message? replyTo = null;
        if (dto.ReplyToMessageId is not null)
        {
            replyTo = await messages.FindByIdAsync(dto.ReplyToMessageId.Value, ct);
            if (replyTo is null || replyTo.ConversationId != conversationId)
                throw new ValidationException("replyToMessageId", "Replied-to message not found in this conversation.");
        }

        Message message;
        Sticker? sticker = null;
        switch (dto.Type)
        {
            case MessageType.Text:
                if (dto.AttachmentId is not null || dto.StickerId is not null)
                    throw new ValidationException("type", "Text messages cannot carry an attachment or sticker.");
                var text = ValidateText(dto.Content, chat.Value.MaxMessageLength, required: true)!;
                message = Message.CreateText(conversationId, me, text, dto.ReplyToMessageId, now, noteContent);
                break;

            case MessageType.Image:
                if (dto.AttachmentId is null)
                    throw new ValidationException("attachmentId", "attachmentId is required for image messages.");
                var attachment = await attachments.FindByIdAsync(dto.AttachmentId.Value, ct)
                                 ?? throw new NotFoundException("Attachment not found.");
                if (attachment.UploaderId != me)
                    throw new ForbiddenException("You can only send images you uploaded.");
                if (await attachments.IsReferencedAsync(attachment.Id, ct))
                    throw new ConflictException("This attachment has already been used.");
                var caption = ValidateText(dto.Content, chat.Value.MaxCaptionLength, required: false);
                message = Message.CreateImage(conversationId, me, attachment.Id, caption, dto.ReplyToMessageId, now);
                break;

            case MessageType.Sticker:
                if (dto.StickerId is null)
                    throw new ValidationException("stickerId", "stickerId is required for sticker messages.");
                sticker = await stickers.FindByIdAsync(dto.StickerId.Value, ct)
                          ?? throw new NotFoundException("Sticker not found.");
                message = Message.CreateSticker(conversationId, me, sticker.Id, dto.ReplyToMessageId, now);
                break;

            default:
                throw new ValidationException("type", "Unsupported message type.");
        }

        message.AttachNavigation(sender, sticker, replyTo);
        await uow.ExecuteInTransactionAsync(async token =>
        {
            await messages.AddAsync(message, token);
            await uow.SaveChangesAsync(token);          // assigns message.Id
            conversation.RegisterMessage(message.Id, message.CreatedAt);
            await uow.SaveChangesAsync(token);
        }, ct);

        var result = message.ToDto();
        await notifier.NotifyMessageReceived(conversation.ActiveMembers.Select(m => m.UserId).ToList(), result, ct);
        return result;
    }

    // โหลดประวัติแชทแบ่งหน้าแบบ cursor (beforeId) ทีละ 30 รายการ (สูงสุด 100) เรียงจากใหม่ไปเก่า
    public async Task<IReadOnlyList<MessageDto>> GetHistoryAsync(Guid me, Guid conversationId, long? beforeId, int limit,
        CancellationToken ct = default)
    {
        var conversation = await conversations.FindByIdWithMembersAsync(conversationId, ct)
                           ?? throw new NotFoundException("Conversation not found.");
        if (!conversation.IsMember(me))
            throw new ForbiddenException("You are not a member of this conversation.");

        var size = limit <= 0 ? chat.Value.PageSize : Math.Min(limit, MaxPageSize);
        var page = await messages.GetPageAsync(conversationId, beforeId, size, ct);
        return page.Select(m => m.ToDto()).ToList();
    }

    // ยกเลิกการส่งข้อความ (BR-8, BR-9, BR-14): เฉพาะผู้ส่งเอง ภายใน 24 ชม. และไม่ใช่ System
    // ล้างเนื้อหา/reaction/noteReply + เลิกปักหมุดถ้าปักอยู่ + ลบไฟล์รูปจาก storage + broadcast MessageUnsent
    public async Task UnsendAsync(Guid me, long messageId, CancellationToken ct = default)
    {
        var message = await messages.FindByIdAsync(messageId, ct) ?? throw new NotFoundException("Message not found.");
        if (message.SenderId != me || message.Type == MessageType.System)
            throw new ForbiddenException("You can only unsend your own messages.");   // BR-8
        if (message.IsUnsent)
            throw new ConflictException("Message was already unsent.");

        var conversation = await conversations.FindByIdWithMembersAsync(message.ConversationId, ct)
                           ?? throw new NotFoundException("Conversation not found.");
        if (!conversation.IsMember(me))
            throw new ForbiddenException("You are not a member of this conversation.");

        var now = clock.UtcNow;
        var window = TimeSpan.FromHours(chat.Value.UnsendWindowHours);
        if (!message.CanUnsend(me, window, now))
            throw new ConflictException("The unsend window has passed.");             // BR-8

        var attachmentId = message.AttachmentId;
        message.Unsend(now);                                                          // BR-9 (also drops reactions)
        var wasPinned = conversation.PinnedMessageId == message.Id && conversation.Unpin(); // BR-14
        await uow.SaveChangesAsync(ct);

        if (attachmentId is not null) await files.DeleteAsync(attachmentId.Value, ct); // BR-9
        await notifier.NotifyMessageUnsent(message.ConversationId, message.Id, ct);
        if (wasPinned)
        {
            foreach (var uid in conversation.ActiveMembers.Select(m => m.UserId).ToList())
            {
                var dto = await dtos.BuildOneAsync(uid, conversation.Id, ct);
                if (dto is not null) await notifier.NotifyConversationChanged(uid, dto, ct);
            }
        }
    }

    // ค้นหาข้อความในห้อง (UC-14): ค้นได้แม้ห้อง 1:1 เป็น read-only (อ่านประวัติได้ตาม BR-5) คืนสูงสุด 50 รายการ
    public async Task<IReadOnlyList<MessageDto>> SearchAsync(Guid me, Guid conversationId, string query, CancellationToken ct = default)
    {
        var text = query?.Trim() ?? "";
        if (text.Length == 0 || text.Length > MaxSearchLength)
            throw new ValidationException("q", $"Search text must be 1-{MaxSearchLength} characters.");

        // Read access only: allowed in read-only rooms too (history stays readable, BR-5).
        if (!await conversations.IsActiveMemberAsync(conversationId, me, ct))
        {
            _ = await conversations.FindByIdWithMembersAsync(conversationId, ct)
                ?? throw new NotFoundException("Conversation not found.");
            throw new ForbiddenException("You are not a member of this conversation.");
        }

        var found = await messages.SearchAsync(conversationId, text, MaxSearchResults, ct);
        return found.Select(m => m.ToDto()).ToList();
    }

    // ใส่/เปลี่ยน Reaction (BR-12): อนุญาตเฉพาะ 6 อีโมจิใน MessageReaction.Allowed, 1 คน 1 อันต่อข้อความ → broadcast ReactionChanged
    public async Task<IReadOnlyList<ReactionDto>> SetReactionAsync(Guid me, long messageId, string emoji, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(emoji) || !MessageReaction.Allowed.Contains(emoji))       // BR-12
            throw new ValidationException("emoji", $"Emoji must be one of: {string.Join(" ", MessageReaction.Allowed)}");

        var message = await LoadReactableAsync(me, messageId, ct);
        if (message.SetReaction(me, emoji, clock.UtcNow))
            await uow.SaveChangesAsync(ct);
        return await PublishReactionsAsync(message, ct);
    }

    public async Task<IReadOnlyList<ReactionDto>> RemoveReactionAsync(Guid me, long messageId, CancellationToken ct = default)
    {
        var message = await LoadReactableAsync(me, messageId, ct);
        if (message.RemoveReaction(me))
            await uow.SaveChangesAsync(ct);
        return await PublishReactionsAsync(message, ct);
    }

    /// <summary>BR-12: members who may write in the room can react to non-system, not-unsent messages.</summary>
    private async Task<Message> LoadReactableAsync(Guid me, long messageId, CancellationToken ct)
    {
        var message = await messages.FindByIdAsync(messageId, ct) ?? throw new NotFoundException("Message not found.");
        var conversation = await conversations.FindByIdWithMembersAsync(message.ConversationId, ct)
                           ?? throw new NotFoundException("Conversation not found.");
        await EnsureCanWriteAsync(conversation, me, ct);
        if (message.Type == MessageType.System)
            throw new ValidationException("messageId", "System messages cannot have reactions.");
        if (message.IsUnsent)
            throw new ConflictException("Message was unsent.");
        return message;
    }

    private async Task<IReadOnlyList<ReactionDto>> PublishReactionsAsync(Message message, CancellationToken ct)
    {
        var reactions = message.Reactions.ToDtos();
        await notifier.NotifyReactionChanged(message.ConversationId, message.Id, reactions, ct);
        return reactions;
    }

    /// <summary>Active member, and for Direct rooms still friends without a block (BR-2 / BR-5).</summary>
    private async Task EnsureCanWriteAsync(Conversation conversation, Guid me, CancellationToken ct)
    {
        if (!conversation.IsMember(me))
            throw new ForbiddenException("You are not a member of this conversation.");

        if (conversation.Type == ConversationType.Direct)
        {
            // Otherwise the room is read-only.
            var other = conversation.OtherMemberId(me)
                        ?? throw new ForbiddenException("This conversation is read-only.");
            if (!await friends.AreFriendsAsync(me, other, ct) || await blocks.ExistsBetweenAsync(me, other, ct))
                throw new ForbiddenException("You can only send messages to friends.");
        }
    }

    public async Task<IReadOnlyList<StickerPackDto>> ListStickersAsync(CancellationToken ct = default)
    {
        var packs = await stickers.ListPacksAsync(ct);
        return packs.Select(p => new StickerPackDto(p.Id, p.Name, p.ThumbnailPath,
            p.Stickers.Select(s => s.ToDto()).ToList())).ToList();
    }

    /// <summary>BR-10: 1..max chars and not whitespace-only (captions may be empty).</summary>
    private static string? ValidateText(string? content, int max, bool required)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            if (required) throw new ValidationException("content", "Message content is required.");
            return null;
        }
        var trimmed = content.Trim();
        if (trimmed.Length > max)
            throw new ValidationException("content", $"Content must be at most {max} characters.");
        return trimmed;
    }
}
