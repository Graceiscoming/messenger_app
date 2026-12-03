// ============================================================================
// MessagesController.cs — REST API หมวดข้อความและสติกเกอร์ (/api/v1/messages/* และ /api/v1/stickers) 4 endpoints
// ครอบคลุม: Unsend ข้อความ, ใส่/ลบ Reaction อีโมจิ และดึงรายการชุด Sticker ทั้งหมด
// ============================================================================
using Messenger.Domain.Dtos;
using Messenger.Domain.Services;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

public sealed class MessagesController(IMessageService messages) : ApiControllerBase
{
    [HttpDelete("messages/{id:long}")]
    public async Task<IActionResult> Unsend(long id, CancellationToken ct)
    {
        await messages.UnsendAsync(CurrentUserId, id, ct);
        return NoContent();
    }

    /// <summary>Adds or replaces the caller's reaction; returns all reactions of the message.</summary>
    [HttpPut("messages/{id:long}/reaction")]
    public async Task<ActionResult<IReadOnlyList<ReactionDto>>> SetReaction(long id, SetReactionDto dto, CancellationToken ct)
        => Ok(await messages.SetReactionAsync(CurrentUserId, id, dto.Emoji, ct));

    /// <summary>Removes the caller's reaction; returns all reactions of the message.</summary>
    [HttpDelete("messages/{id:long}/reaction")]
    public async Task<ActionResult<IReadOnlyList<ReactionDto>>> RemoveReaction(long id, CancellationToken ct)
        => Ok(await messages.RemoveReactionAsync(CurrentUserId, id, ct));

    [HttpGet("stickers")]
    public async Task<ActionResult<IReadOnlyList<StickerPackDto>>> Stickers(CancellationToken ct)
        => Ok(await messages.ListStickersAsync(ct));
}
