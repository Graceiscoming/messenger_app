using System.Net;
using Messenger.Api.Contracts;
using Messenger.Domain.Dtos;

namespace Messenger.Api.Tests;

[Collection("api")]
public class NicknameTests(ApiFixture fx)
{
    [Fact]
    public async Task Set_list_rename_and_clear_nickname_is_private_to_owner()
    {
        var (a, b, _) = await Api.FriendPair(fx.Factory);

        var set = await a.Ok<NicknameDto>(await a.Put($"/api/v1/users/{b.Id}/nickname", new SetNicknameRequest("  Bobby  ")), HttpStatusCode.OK);
        Assert.Equal(new NicknameDto(b.Id, "Bobby"), set);
        await a.Ok<NicknameDto>(await a.Put($"/api/v1/users/{b.Id}/nickname", new SetNicknameRequest("บ๊อบ")), HttpStatusCode.OK);

        var mine = await a.Ok<List<NicknameDto>>(await a.Http.GetAsync("/api/v1/users/nicknames"), HttpStatusCode.OK);
        Assert.Equal("บ๊อบ", Assert.Single(mine).Nickname);
        Assert.Empty(await b.Ok<List<NicknameDto>>(await b.Http.GetAsync("/api/v1/users/nicknames"), HttpStatusCode.OK));

        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/v1/users/{a.Id}/nickname", new SetNicknameRequest("me"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.Put($"/api/v1/users/{b.Id}/nickname", new SetNicknameRequest(new string('x', 51)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.Put($"/api/v1/users/{Guid.NewGuid()}/nickname", new SetNicknameRequest("x"))).StatusCode);

        await a.NoContent(await a.Put($"/api/v1/users/{b.Id}/nickname", new SetNicknameRequest("  ")));
        Assert.Empty(await a.Ok<List<NicknameDto>>(await a.Http.GetAsync("/api/v1/users/nicknames"), HttpStatusCode.OK));

        await a.Ok<NicknameDto>(await a.Put($"/api/v1/users/{b.Id}/nickname", new SetNicknameRequest("again")), HttpStatusCode.OK);
        await a.NoContent(await a.Http.DeleteAsync($"/api/v1/users/{b.Id}/nickname"));
        Assert.Empty(await a.Ok<List<NicknameDto>>(await a.Http.GetAsync("/api/v1/users/nicknames"), HttpStatusCode.OK));
    }
}
