using System.Net;
using System.Text.Json;
using Messenger.Domain.Dtos;
using Microsoft.AspNetCore.SignalR.Client;

namespace Messenger.Api.Tests;

[Collection("api")]
public class ReactionSearchPinApiTests(ApiFixture fx)
{
    [Fact]
    public async Task Reaction_set_replace_remove_and_shown_in_history()
    {
        var (a, b, conv) = await Api.FriendPair(fx.Factory);
        var m = await Api.SendText(a, conv.Id, "hi");
        var url = $"/api/v1/messages/{m.Id}/reaction";

        var r1 = await b.Ok<List<ReactionDto>>(await b.Put(url, new SetReactionDto("👍")), HttpStatusCode.OK);
        Assert.Equal("👍", Assert.Single(r1).Emoji);
        await a.Ok<List<ReactionDto>>(await a.Put(url, new SetReactionDto("👍")), HttpStatusCode.OK);
        var r2 = await b.Ok<List<ReactionDto>>(await b.Put(url, new SetReactionDto("❤️")), HttpStatusCode.OK);
        Assert.Equal(new[] { "👍", "❤️" }, r2.Select(x => x.Emoji));

        var hist = await a.Ok<List<MessageDto>>(await a.Http.GetAsync($"/api/v1/conversations/{conv.Id}/messages"), HttpStatusCode.OK);
        Assert.Equal(2, hist.Single(x => x.Id == m.Id).Reactions.Count);

        var r3 = await b.Ok<List<ReactionDto>>(await b.Http.DeleteAsync(url), HttpStatusCode.OK);
        Assert.Equal(new[] { a.Id }, Assert.Single(r3).UserIds);
    }

    [Fact]
    public async Task Reaction_invalid_emoji_400_and_outsider_403()
    {
        var (a, _, conv) = await Api.FriendPair(fx.Factory);
        var m = await Api.SendText(a, conv.Id, "hi");
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/v1/messages/{m.Id}/reaction", new SetReactionDto("🍕"))).StatusCode);
        var outsider = await Api.Register(fx.Factory);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.Put($"/api/v1/messages/{m.Id}/reaction", new SetReactionDto("👍"))).StatusCode);
    }

    [Fact]
    public async Task Reaction_is_pushed_over_signalr()
    {
        var (a, b, conv) = await Api.FriendPair(fx.Factory);
        var m = await Api.SendText(a, conv.Id, "hi");
        await using var hub = await a.ConnectHub();
        var got = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<JsonElement>("ReactionChanged", e => got.TrySetResult(e));

        await b.Ok<List<ReactionDto>>(await b.Put($"/api/v1/messages/{m.Id}/reaction", new SetReactionDto("😂")), HttpStatusCode.OK);

        var e = await Api.Next(got);
        Assert.Equal(m.Id, e.GetProperty("messageId").GetInt64());
        Assert.Equal("😂", e.GetProperty("reactions")[0].GetProperty("emoji").GetString());
    }

    [Fact]
    public async Task Search_is_case_insensitive_and_treats_wildcards_literally()
    {
        var (a, b, conv) = await Api.FriendPair(fx.Factory);
        await Api.SendText(a, conv.Id, "Sale 50% off");
        await Api.SendText(b, conv.Id, "50 people came");
        await Api.SendText(b, conv.Id, "file_name.txt");
        await Api.SendText(b, conv.Id, "filexname.txt");

        async Task<List<MessageDto>> Find(string q) => await a.Ok<List<MessageDto>>(
            await a.Http.GetAsync($"/api/v1/conversations/{conv.Id}/messages/search?q={Uri.EscapeDataString(q)}"), HttpStatusCode.OK);

        Assert.Equal("Sale 50% off", Assert.Single(await Find("50%")).Content);
        Assert.Equal("file_name.txt", Assert.Single(await Find("_name")).Content);
        Assert.Equal("Sale 50% off", Assert.Single(await Find("SALE 50")).Content);
    }

    [Fact]
    public async Task Search_empty_query_400_and_outsider_403()
    {
        var (a, _, conv) = await Api.FriendPair(fx.Factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Http.GetAsync($"/api/v1/conversations/{conv.Id}/messages/search?q=")).StatusCode);
        var outsider = await Api.Register(fx.Factory);
        Assert.Equal(HttpStatusCode.Forbidden, (await outsider.Http.GetAsync($"/api/v1/conversations/{conv.Id}/messages/search?q=x")).StatusCode);
    }

    [Fact]
    public async Task Pin_unpin_and_unsend_clears_pin()
    {
        var (a, b, conv) = await Api.FriendPair(fx.Factory);
        var m = await Api.SendText(a, conv.Id, "address: 12 Main St");

        var pinned = await b.Ok<ConversationDto>(await b.Put($"/api/v1/conversations/{conv.Id}/pin", new PinMessageDto(m.Id)), HttpStatusCode.OK);
        Assert.Equal(m.Id, pinned.PinnedMessage!.Message.Id);
        Assert.Equal(b.Id, pinned.PinnedMessage.PinnedBy!.Id);

        var list = await a.Ok<List<ConversationDto>>(await a.Http.GetAsync("/api/v1/conversations"), HttpStatusCode.OK);
        Assert.Equal(m.Id, list.Single(c => c.Id == conv.Id).PinnedMessage!.Message.Id);

        var unpinned = await a.Ok<ConversationDto>(await a.Http.DeleteAsync($"/api/v1/conversations/{conv.Id}/pin"), HttpStatusCode.OK);
        Assert.Null(unpinned.PinnedMessage);

        await b.Ok<ConversationDto>(await b.Put($"/api/v1/conversations/{conv.Id}/pin", new PinMessageDto(m.Id)), HttpStatusCode.OK);
        await a.NoContent(await a.Http.DeleteAsync($"/api/v1/messages/{m.Id}"));
        var after = await a.Ok<ConversationDto>(await a.Http.GetAsync($"/api/v1/conversations/{conv.Id}"), HttpStatusCode.OK);
        Assert.Null(after.PinnedMessage); // BR-14
    }

    [Fact]
    public async Task Pin_in_group_requires_owner_or_admin()
    {
        var owner = await Api.Register(fx.Factory);
        var member = await Api.Register(fx.Factory);
        var other = await Api.Register(fx.Factory);
        await Api.BecomeFriends(owner, member);
        await Api.BecomeFriends(owner, other);
        var g = await Api.Group(owner, "Trip", member, other);
        var m = await Api.SendText(member, g.Id, "meet at 8");

        Assert.Equal(HttpStatusCode.Forbidden, (await member.Put($"/api/v1/conversations/{g.Id}/pin", new PinMessageDto(m.Id))).StatusCode);
        await owner.Ok<ConversationDto>(await owner.Put($"/api/v1/conversations/{g.Id}/pin", new PinMessageDto(m.Id)), HttpStatusCode.OK);
    }
}
