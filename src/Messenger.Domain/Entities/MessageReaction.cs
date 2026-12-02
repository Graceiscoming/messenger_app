namespace Messenger.Domain.Entities;

/// <summary>One emoji reaction of one user on one message (at most one per user per message).</summary>
public sealed class MessageReaction
{
    /// <summary>The reactions a client may send. Kept small so the UI can offer them as one row of buttons.</summary>
    public static readonly IReadOnlyList<string> Allowed = ["👍", "❤️", "😂", "😮", "😢", "🙏"];

    private MessageReaction() { }

    internal MessageReaction(long messageId, Guid userId, string emoji, DateTime now)
    {
        MessageId = messageId;
        UserId = userId;
        Emoji = emoji;
        CreatedAt = now;
    }

    public long MessageId { get; private set; }
    public Guid UserId { get; private set; }
    public string Emoji { get; private set; } = null!;
    public DateTime CreatedAt { get; private set; }

    internal void Change(string emoji, DateTime now)
    {
        Emoji = emoji;
        CreatedAt = now;
    }
}
