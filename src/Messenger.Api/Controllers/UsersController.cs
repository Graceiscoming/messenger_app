// ============================================================================
// UsersController.cs — REST API หมวดผู้ใช้ (/api/v1/users/*) ทั้งหมด 9 endpoints
// ครอบคลุม: ดู/แก้โปรไฟล์, อัปโหลดรูปโปรไฟล์, ค้นหา username, ชื่อเล่นส่วนตัว (nicknames), บล็อก/เลิกบล็อก
// ============================================================================
using Messenger.Api.Contracts;
using Messenger.Domain.Dtos;
using Messenger.Domain.Services;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[Route("api/v1/users")]
public sealed class UsersController(IUserService users) : ApiControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> GetMe(CancellationToken ct)
        => await users.GetProfileAsync(CurrentUserId, ct);

    [HttpPut("me")]
    public async Task<ActionResult<UserDto>> UpdateMe(UpdateProfileDto dto, CancellationToken ct)
        => await users.UpdateProfileAsync(CurrentUserId, dto, ct);

    [HttpPut("me/avatar")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<UserDto>> SetAvatar(IFormFile? file, CancellationToken ct)
    {
        var f = RequireFile(file);
        await using var stream = await OpenSeekableAsync(f, ct);
        return await users.SetAvatarAsync(CurrentUserId, stream, f.FileName, f.ContentType, ct);
    }

    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> Search([FromQuery] string? username, CancellationToken ct)
        => Ok(await users.SearchAsync(CurrentUserId, username ?? string.Empty, ct));

    /// <summary>Nicknames the caller has given other users (private to the caller).</summary>
    [HttpGet("nicknames")]
    public async Task<ActionResult<IReadOnlyList<NicknameDto>>> ListNicknames(CancellationToken ct)
        => Ok(await users.ListNicknamesAsync(CurrentUserId, ct));

    /// <summary>Sets the caller's nickname for a user; a blank nickname clears it (204).</summary>
    [HttpPut("{id:guid}/nickname")]
    [ProducesResponseType<NicknameDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetNickname(Guid id, SetNicknameRequest request, CancellationToken ct)
        => await users.SetNicknameAsync(CurrentUserId, id, request.Nickname, ct) is { } dto ? Ok(dto) : NoContent();

    [HttpDelete("{id:guid}/nickname")]
    public async Task<IActionResult> ClearNickname(Guid id, CancellationToken ct)
    {
        await users.SetNicknameAsync(CurrentUserId, id, null, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/block")]
    public async Task<IActionResult> Block(Guid id, CancellationToken ct)
    {
        await users.BlockAsync(CurrentUserId, id, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/block")]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken ct)
    {
        await users.UnblockAsync(CurrentUserId, id, ct);
        return NoContent();
    }
}
