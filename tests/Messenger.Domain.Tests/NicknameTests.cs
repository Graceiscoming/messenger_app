using Messenger.Domain.Entities;
using Messenger.Domain.Exceptions;
using Messenger.Domain.Tests.TestKit;

namespace Messenger.Domain.Tests;

public class NicknameTests
{
    private readonly World w = new();
    private readonly User a, b, c;

    public NicknameTests()
    {
        a = w.AddUser("alice"); b = w.AddUser("bob"); c = w.AddUser("carol");
    }

    [Fact]
    public async Task Set_TrimsAndLists()
    {
        var dto = await w.Users.SetNicknameAsync(a.Id, b.Id, "  บ๊อบบี้  ");
        Assert.Equal("บ๊อบบี้", dto?.Nickname);
        var list = await w.Users.ListNicknamesAsync(a.Id);
        Assert.Equal(b.Id, Assert.Single(list).UserId);
    }

    [Fact]
    public async Task Set_Again_Renames()
    {
        await w.Users.SetNicknameAsync(a.Id, b.Id, "one");
        await w.Users.SetNicknameAsync(a.Id, b.Id, "two");
        Assert.Equal("two", Assert.Single(w.Db.Nicknames).Nickname);
    }

    [Fact]
    public async Task Nicknames_ArePrivateToOwner()
    {
        await w.Users.SetNicknameAsync(a.Id, b.Id, "bb");
        Assert.Empty(await w.Users.ListNicknamesAsync(b.Id));
        Assert.Empty(await w.Users.ListNicknamesAsync(c.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Blank_ClearsExisting(string? value)
    {
        await w.Users.SetNicknameAsync(a.Id, b.Id, "bb");
        Assert.Null(await w.Users.SetNicknameAsync(a.Id, b.Id, value));
        Assert.Empty(w.Db.Nicknames);
    }

    [Fact]
    public async Task Clear_WhenNone_IsNoOp()
        => Assert.Null(await w.Users.SetNicknameAsync(a.Id, b.Id, null));

    [Fact]
    public async Task TooLong_Throws()
        => await Assert.ThrowsAsync<ValidationException>(
            () => w.Users.SetNicknameAsync(a.Id, b.Id, new string('x', UserNickname.MaxLength + 1)));

    [Fact]
    public async Task Self_Throws()
        => await Assert.ThrowsAsync<ValidationException>(() => w.Users.SetNicknameAsync(a.Id, a.Id, "me"));

    [Fact]
    public async Task UnknownUser_NotFound()
        => await Assert.ThrowsAsync<NotFoundException>(() => w.Users.SetNicknameAsync(a.Id, Guid.NewGuid(), "x"));
}
