using Messenger.Domain.Dtos;
using Messenger.Domain.Entities;
using Messenger.Domain.Enums;
using Messenger.Domain.Exceptions;
using Messenger.Domain.Tests.TestKit;
using NSubstitute;

namespace Messenger.Domain.Tests;

/// <summary>Reactions (BR-12), message search, and pinned messages (BR-13, BR-14).</summary>
public class ReactionSearchPinTests
{
    private readonly World w = new();
    private readonly User a, b, c;
    private readonly Conversation direct;

    public ReactionSearchPinTests()
    {
        a = w.AddUser("alice"); b = w.AddUser("bob"); c = w.AddUser("carol");
        direct = w.MakeFriends(a, b);
        w.MakeFriends(a, c);
    }

    // ---------------------------------------------------------------- reactions

    [Fact]
    public async Task React_AddsReactionAndBroadcastsToRoom()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        var r = await w.Messages.SetReactionAsync(b.Id, m.Id, "❤️");

        var only = Assert.Single(r);
        Assert.Equal("❤️", only.Emoji);
        Assert.Equal(new[] { b.Id }, only.UserIds);
        await w.Notifier.Received(1).NotifyReactionChanged(direct.Id, m.Id,
            Arg.Is<IReadOnlyList<ReactionDto>>(x => x.Count == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task React_SecondEmojiReplacesFirst_OnePerUser_BR12()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.SetReactionAsync(b.Id, m.Id, "👍");
        var r = await w.Messages.SetReactionAsync(b.Id, m.Id, "😂");
        Assert.Equal("😂", Assert.Single(r).Emoji);
    }

    [Fact]
    public async Task React_TwoUsersSameEmoji_GroupedInOneEntry()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.SetReactionAsync(a.Id, m.Id, "👍");
        var r = await w.Messages.SetReactionAsync(b.Id, m.Id, "👍");
        Assert.Equal(new[] { a.Id, b.Id }, Assert.Single(r).UserIds);
    }

    [Fact]
    public async Task React_ShownInHistory()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.SetReactionAsync(b.Id, m.Id, "🙏");
        var page = await w.Messages.GetHistoryAsync(a.Id, direct.Id, null, 10);
        Assert.Equal("🙏", Assert.Single(Assert.Single(page).Reactions).Emoji);
    }

    [Fact]
    public async Task RemoveReaction_RemovesOnlyMine()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.SetReactionAsync(a.Id, m.Id, "👍");
        await w.Messages.SetReactionAsync(b.Id, m.Id, "👍");
        var r = await w.Messages.RemoveReactionAsync(b.Id, m.Id);
        Assert.Equal(new[] { a.Id }, Assert.Single(r).UserIds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("🍕")]
    [InlineData("<script>")]
    public async Task React_EmojiNotAllowed_ThrowsValidation_BR12(string emoji)
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await Assert.ThrowsAsync<ValidationException>(() => w.Messages.SetReactionAsync(b.Id, m.Id, emoji));
    }

    [Fact]
    public async Task React_ByNonMember_ThrowsForbidden()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await Assert.ThrowsAsync<ForbiddenException>(() => w.Messages.SetReactionAsync(c.Id, m.Id, "👍"));
    }

    [Fact]
    public async Task React_InReadOnlyDirectRoom_ThrowsForbidden_BR5()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Friends.RemoveFriendAsync(a.Id, b.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => w.Messages.SetReactionAsync(b.Id, m.Id, "👍"));
    }

    [Fact]
    public async Task React_UnsentMessage_ThrowsConflict()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.UnsendAsync(a.Id, m.Id);
        await Assert.ThrowsAsync<ConflictException>(() => w.Messages.SetReactionAsync(b.Id, m.Id, "👍"));
    }

    [Fact]
    public async Task React_UnknownMessage_ThrowsNotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() => w.Messages.SetReactionAsync(a.Id, 999, "👍"));

    [Fact]
    public async Task Unsend_DropsReactions_BR9()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Messages.SetReactionAsync(b.Id, m.Id, "👍");
        await w.Messages.UnsendAsync(a.Id, m.Id);
        var page = await w.Messages.GetHistoryAsync(a.Id, direct.Id, null, 10);
        Assert.Empty(Assert.Single(page).Reactions);
        Assert.Empty(w.Db.Messages.Single().Reactions);
    }

    // ---------------------------------------------------------------- search

    [Fact]
    public async Task Search_CaseInsensitive_NewestFirst()
    {
        await w.SendText(a, direct.Id, "Meeting at 5");
        await w.SendText(b, direct.Id, "ok");
        await w.SendText(b, direct.Id, "the MEETING moved");
        var r = await w.Messages.SearchAsync(a.Id, direct.Id, "  meeting ");
        Assert.Equal(new[] { "the MEETING moved", "Meeting at 5" }, r.Select(m => m.Content));
    }

    [Fact]
    public async Task Search_SkipsUnsentMessages()
    {
        var m = await w.SendText(a, direct.Id, "secret plan");
        await w.Messages.UnsendAsync(a.Id, m.Id);
        Assert.Empty(await w.Messages.SearchAsync(b.Id, direct.Id, "plan"));
    }

    [Fact]
    public async Task Search_OnlyThisRoom()
    {
        var other = w.Db.Conversations.Single(x => x.IsMember(a.Id) && x.IsMember(c.Id));
        await w.SendText(a, other.Id, "hello carol");
        await w.SendText(a, direct.Id, "hello bob");
        var r = await w.Messages.SearchAsync(a.Id, direct.Id, "hello");
        Assert.Equal("hello bob", Assert.Single(r).Content);
    }

    [Fact]
    public async Task Search_ReadOnlyRoom_StillAllowed_BR5()
    {
        await w.SendText(a, direct.Id, "old news");
        await w.Friends.RemoveFriendAsync(a.Id, b.Id);
        Assert.Single(await w.Messages.SearchAsync(b.Id, direct.Id, "news"));
    }

    [Fact]
    public async Task Search_ByNonMember_ThrowsForbidden()
        => await Assert.ThrowsAsync<ForbiddenException>(() => w.Messages.SearchAsync(c.Id, direct.Id, "x"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Search_EmptyQuery_ThrowsValidation(string q)
        => await Assert.ThrowsAsync<ValidationException>(() => w.Messages.SearchAsync(a.Id, direct.Id, q));

    [Fact]
    public async Task Search_TooLongQuery_ThrowsValidation()
        => await Assert.ThrowsAsync<ValidationException>(() => w.Messages.SearchAsync(a.Id, direct.Id, new string('x', 101)));

    // ---------------------------------------------------------------- pin

    [Fact]
    public async Task Pin_Direct_EitherMember_ReturnsPinnedAndNotifiesBoth()
    {
        var m = await w.SendText(a, direct.Id, "address: 12 Main St");
        var dto = await w.Conversations.PinAsync(b.Id, direct.Id, m.Id);

        Assert.NotNull(dto.PinnedMessage);
        Assert.Equal(m.Id, dto.PinnedMessage!.Message.Id);
        Assert.Equal(b.Id, dto.PinnedMessage.PinnedBy!.Id);
        await w.Notifier.Received(1).NotifyConversationChanged(a.Id, Arg.Any<ConversationDto>(), Arg.Any<CancellationToken>());
        await w.Notifier.Received(1).NotifyConversationChanged(b.Id, Arg.Any<ConversationDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pin_ReplacesPreviousPin()
    {
        var m1 = await w.SendText(a, direct.Id, "one");
        var m2 = await w.SendText(a, direct.Id, "two");
        await w.Conversations.PinAsync(a.Id, direct.Id, m1.Id);
        var dto = await w.Conversations.PinAsync(a.Id, direct.Id, m2.Id);
        Assert.Equal(m2.Id, dto.PinnedMessage!.Message.Id);
    }

    [Fact]
    public async Task Pin_Group_MemberIsForbidden_AdminAllowed_BR13()
    {
        var g = w.AddGroup(a, b, c);
        var m = await w.SendText(b, g.Id, "trip on Friday");

        await Assert.ThrowsAsync<ForbiddenException>(() => w.Conversations.PinAsync(b.Id, g.Id, m.Id));

        World.SetRole(g, b.Id, MemberRole.Admin);
        var dto = await w.Conversations.PinAsync(b.Id, g.Id, m.Id);
        Assert.Equal(m.Id, dto.PinnedMessage!.Message.Id);
    }

    [Fact]
    public async Task Pin_MessageFromAnotherRoom_ThrowsNotFound()
    {
        var other = w.Db.Conversations.Single(x => x.IsMember(a.Id) && x.IsMember(c.Id));
        var m = await w.SendText(a, other.Id, "elsewhere");
        await Assert.ThrowsAsync<NotFoundException>(() => w.Conversations.PinAsync(a.Id, direct.Id, m.Id));
    }

    [Fact]
    public async Task Pin_SystemMessage_ThrowsValidation()
    {
        var g = await w.Conversations.CreateGroupAsync(a.Id, new CreateGroupDto("Team", new[] { b.Id }));
        var system = w.Db.Messages.First(x => x.ConversationId == g.Id && x.Type == MessageType.System);
        await Assert.ThrowsAsync<ValidationException>(() => w.Conversations.PinAsync(a.Id, g.Id, system.Id));
    }

    [Fact]
    public async Task Pin_InReadOnlyDirectRoom_ThrowsForbidden_BR5()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Friends.RemoveFriendAsync(a.Id, b.Id);
        await Assert.ThrowsAsync<ForbiddenException>(() => w.Conversations.PinAsync(a.Id, direct.Id, m.Id));
    }

    [Fact]
    public async Task Pin_ByNonMember_ThrowsForbidden()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await Assert.ThrowsAsync<ForbiddenException>(() => w.Conversations.PinAsync(c.Id, direct.Id, m.Id));
    }

    [Fact]
    public async Task Unpin_ClearsPin()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Conversations.PinAsync(a.Id, direct.Id, m.Id);
        var dto = await w.Conversations.UnpinAsync(b.Id, direct.Id);
        Assert.Null(dto.PinnedMessage);
        Assert.Null(direct.PinnedMessageId);
    }

    [Fact]
    public async Task Unsend_PinnedMessage_ClearsPinAndNotifies_BR14()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Conversations.PinAsync(a.Id, direct.Id, m.Id);
        w.Notifier.ClearReceivedCalls();

        await w.Messages.UnsendAsync(a.Id, m.Id);

        Assert.Null(direct.PinnedMessageId);
        await w.Notifier.Received(1).NotifyConversationChanged(b.Id,
            Arg.Is<ConversationDto>(x => x.PinnedMessage == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pin_AppearsInConversationList()
    {
        var m = await w.SendText(a, direct.Id, "hi");
        await w.Conversations.PinAsync(a.Id, direct.Id, m.Id);
        var list = await w.Conversations.ListAsync(b.Id);
        Assert.Equal(m.Id, list.Single(x => x.Id == direct.Id).PinnedMessage!.Message.Id);
    }
}
