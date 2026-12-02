namespace Messenger.Domain.Entities;

/// <summary>
/// A private nickname one user gives another. Only the owner sees it; it replaces the target's display name
/// in the owner's UI. One per (owner, target).
/// </summary>
public sealed class UserNickname
{
    public const int MaxLength = 50;

    private UserNickname() { }

    public Guid OwnerId { get; private set; }
    public Guid TargetId { get; private set; }
    public string Nickname { get; private set; } = null!;
    public DateTime UpdatedAt { get; private set; }

    public static UserNickname Create(Guid ownerId, Guid targetId, string nickname, DateTime now) => new()
    {
        OwnerId = ownerId, TargetId = targetId, Nickname = nickname, UpdatedAt = now,
    };

    public void Rename(string nickname, DateTime now)
    {
        Nickname = nickname;
        UpdatedAt = now;
    }
}
