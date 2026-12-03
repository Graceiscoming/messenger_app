// ============================================================================
// Conversation.cs — Domain Entity ของห้องแชท (ทั้ง Direct 1:1 และ Group)
// ใช้ private setter + factory methods (CreateDirect / CreateGroup) เพื่อบังคับความถูกต้องในตัว Entity
// ============================================================================
using Messenger.Domain.Enums;
using Messenger.Domain.Exceptions;

namespace Messenger.Domain.Entities;

public sealed class Conversation
{
    // EF Core maps the Members navigation through this backing field (convention: _members).
    private readonly List<ConversationMember> _members = new();

    private Conversation() { }

    public Guid Id { get; private set; }
    public ConversationType Type { get; private set; }
    public string? Name { get; private set; }
    public Guid? AvatarAttachmentId { get; private set; }
    /// <summary>"minId_maxId" for Direct conversations, null for groups.</summary>
    public string? DirectKey { get; private set; }
    public Guid? CreatedById { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public long? LastMessageId { get; private set; }
    public DateTime? LastMessageAt { get; private set; }
    /// <summary>The one pinned message of the room (null = nothing pinned).</summary>
    public long? PinnedMessageId { get; private set; }
    public Guid? PinnedById { get; private set; }
    public DateTime? PinnedAt { get; private set; }

    /// <summary>All members including those who left (LeftAt != null).</summary>
    public IReadOnlyCollection<ConversationMember> Members => _members;
    public IEnumerable<ConversationMember> ActiveMembers => _members.Where(m => m.IsActive);
    public bool IsGroup => Type == ConversationType.Group;

    // สร้าง DirectKey แบบคงที่ "idเล็ก_idใหญ่" ไม่ว่าใครเริ่มแชทก่อนก็ได้ค่าเดียวกัน (บังคับ UNIQUE ใน DB ตาม BR-4)
    public static string BuildDirectKey(Guid a, Guid b)
        => a.CompareTo(b) <= 0 ? $"{a}_{b}" : $"{b}_{a}";

    public static Conversation CreateDirect(Guid a, Guid b, DateTime now)
    {
        var c = new Conversation
        {
            Id = Guid.NewGuid(),
            Type = ConversationType.Direct,
            DirectKey = BuildDirectKey(a, b),
            CreatedAt = now,
        };
        c._members.Add(new ConversationMember(c.Id, a, MemberRole.Member, now));
        c._members.Add(new ConversationMember(c.Id, b, MemberRole.Member, now));
        return c;
    }

    public static Conversation CreateGroup(string name, Guid ownerId, IEnumerable<Guid> memberIds, DateTime now)
    {
        var c = new Conversation
        {
            Id = Guid.NewGuid(),
            Type = ConversationType.Group,
            Name = name.Trim(),
            CreatedById = ownerId,
            CreatedAt = now,
        };
        c._members.Add(new ConversationMember(c.Id, ownerId, MemberRole.Owner, now));
        foreach (var id in memberIds.Where(i => i != ownerId).Distinct())
            c._members.Add(new ConversationMember(c.Id, id, MemberRole.Member, now));
        return c;
    }

    public ConversationMember? GetMember(Guid userId) => _members.FirstOrDefault(m => m.UserId == userId);
    public bool IsMember(Guid userId) => GetMember(userId) is { IsActive: true };

    /// <summary>The other participant of a Direct conversation.</summary>
    public Guid? OtherMemberId(Guid userId)
        => _members.Where(m => m.UserId != userId).Select(m => (Guid?)m.UserId).FirstOrDefault();

    public void AddMember(Guid userId, MemberRole role, DateTime now)
    {
        var existing = GetMember(userId);
        if (existing is null)
            _members.Add(new ConversationMember(Id, userId, role, now));
        else if (existing.IsActive)
            throw new ConflictException("User is already a member.");
        else
            existing.Rejoin(role, now);
    }

    public void RemoveMember(Guid userId, DateTime now)
    {
        var m = GetMember(userId);
        if (m is not { IsActive: true }) throw new NotFoundException("Member not found.");
        m.Leave(now);
    }

    public void Rename(string name) => Name = name.Trim();
    public void SetAvatar(Guid? attachmentId) => AvatarAttachmentId = attachmentId;

    /// <summary>Pins a message, replacing any previous pin (one pin per room).</summary>
    public void Pin(long messageId, Guid byUserId, DateTime now)
    {
        PinnedMessageId = messageId;
        PinnedById = byUserId;
        PinnedAt = now;
    }

    /// <summary>Clears the pin. Returns false if nothing was pinned.</summary>
    public bool Unpin()
    {
        if (PinnedMessageId is null) return false;
        PinnedMessageId = null;
        PinnedById = null;
        PinnedAt = null;
        return true;
    }

    public void RegisterMessage(long messageId, DateTime at)
    {
        if (LastMessageId is null || messageId > LastMessageId)
        {
            LastMessageId = messageId;
            LastMessageAt = at;
        }
    }
}
