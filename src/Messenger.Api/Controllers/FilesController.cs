// ============================================================================
// FilesController.cs — REST API อัปโหลดและดาวน์โหลดรูปภาพ (/api/v1/files/*) 2 endpoints
// POST /images → ตรวจ magic bytes & ขนาด ≤ 5 MB แล้วคืน attachmentId (ใช้แนบกับข้อความ)
// GET /{attachmentId} → ตรวจสิทธิ์ก่อนส่งไฟล์ (ต้องเป็นผู้ส่ง, สมาชิกห้อง, หรือเป็นรูปโปรไฟล์/กลุ่ม)
// ============================================================================
using Messenger.Domain.Dtos;
using Messenger.Domain.Services;
using Microsoft.AspNetCore.Mvc;

namespace Messenger.Api.Controllers;

[Route("api/v1/files")]
public sealed class FilesController(IFileStorageService files) : ApiControllerBase
{
    [HttpPost("images")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<AttachmentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> UploadImage(IFormFile? file, CancellationToken ct)
    {
        var f = RequireFile(file);
        await using var stream = await OpenSeekableAsync(f, ct);
        return Created(await files.SaveImageAsync(CurrentUserId, stream, f.FileName, f.ContentType, ct));
    }

    [HttpGet("{attachmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid attachmentId, CancellationToken ct)
    {
        var file = await files.OpenReadAsync(CurrentUserId, attachmentId, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, max-age=3600";
        return File(file.Content, file.ContentType); // FileStreamResult disposes the stream
    }
}
