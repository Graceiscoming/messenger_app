// ============================================================================
// Message.cs — Domain Entity ของข้อความ (Text / Image / Sticker / System)
// คุมกฎ Unsend (BR-8, BR-9) และจัดการรายการ Reaction ของข้อความ (BR-12) ผ่าน backing field _reactions
// ============================================================================
using Messenger.Domain.Enums;

namespace Messenger.Domain.Entities;

public sealed class Message
{
    // EF Core maps the Reactions navigation through this backing field (convention: _reactions).
    private readonly List<MessageReaction> _reactions = new();

    private Message() { }

    public long Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid SenderId { get; private set; }
    public MessageType Type { get; private set; }
    public string? Content { get; private set; }
    public Guid? AttachmentId { get; private set; }
    public int? StickerId { get; private set; }
    public long? ReplyToMessageId { get; private set; }
    /// <summary>Snapshot of the note text this message replies to (notes expire, so the text is copied).</summary>
    public string? NoteReplyContent { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UnsentAt { get; private set; }

    /// <summary>Navigations; repositories must load Sender, Sticker and ReplyTo (with its Sender) for reads.</summary>
    public User? Sender { get; private set; }
    public Sticker? Sticker { get; private set; }
    public Message? ReplyTo { get; private set; }

    /// <summary>Repositories must load it for history/search reads (not needed for conversation last-message previews).</summary>
    public IReadOnlyCollection<MessageReaction> Reactions => _reactions;

    public bool IsUnsent => UnsentAt is not null;

    public static Message CreateText(Guid conversationId, Guid senderId, string content, long? replyTo, DateTime now,
        string? noteReplyContent = null) => new()
    {
        ConversationId = conversationId, SenderId = senderId, Type = MessageType.Text,
        Content = content, ReplyToMessageId = replyTo, NoteReplyContent = noteReplyContent, CreatedAt = now,
    };

    public static Message CreateImage(Guid conversationId, Guid senderId, Guid attachmentId, string? caption, long? replyTo, DateTime now) => new()
    {
        ConversationId = conversationId, SenderId = senderId, Type = MessageType.Image,
        AttachmentId = attachmentId, Content = caption, ReplyToMessageId = replyTo, CreatedAt = now,
    };

    public static Message CreateSticker(Guid conversationId, Guid senderId, int stickerId, long? replyTo, DateTime now) => new()
    {
        ConversationId = conversationId, SenderId = senderId, Type = MessageType.Sticker,
        StickerId = stickerId, ReplyToMessageId = replyTo, CreatedAt = now,
    };

    public static Message CreateSystem(Guid conversationId, Guid actorId, string content, DateTime now) => new()
    {
        ConversationId = conversationId, SenderId = actorId, Type = MessageType.System,
        Content = content, CreatedAt = now,
    };

    public bool CanUnsend(Guid userId, TimeSpan window, DateTime now)
        => Type != MessageType.System && SenderId == userId && !IsUnsent && now - CreatedAt <= window;

    /// <summary>Marks as unsent and clears content, attachment link and sticker (BR-9).</summary>
    public void Unsend(DateTime now)
    {
        UnsentAt = now;
        Content = null;
        NoteReplyContent = null;
        AttachmentId = null;
        StickerId = null;
        Sticker = null;
        _reactions.Clear();
    }

    /// <summary>Adds the user's reaction or replaces their previous emoji. Returns false if nothing changed.</summary>
    public bool SetReaction(Guid userId, string emoji, DateTime now)
    {
        var existing = _reactions.FirstOrDefault(r => r.UserId == userId);
        if (existing is null)
        {
            _reactions.Add(new MessageReaction(Id, userId, emoji, now));
            return true;
        }
        if (existing.Emoji == emoji) return false;
        existing.Change(emoji, now);
        return true;
    }

    /// <summary>Removes the user's reaction. Returns false if they had none.</summary>
    public bool RemoveReaction(Guid userId)
    {
        var existing = _reactions.FirstOrDefault(r => r.UserId == userId);
        return existing is not null && _reactions.Remove(existing);
    }

    public void AttachNavigation(User? sender, Sticker? sticker, Message? replyTo)
    {
        Sender = sender;
        Sticker = sticker;
        ReplyTo = replyTo;
    }
}
