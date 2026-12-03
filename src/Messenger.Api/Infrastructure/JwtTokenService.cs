// ============================================================================
// JwtTokenService.cs — สร้าง JWT Access Token (HMAC-SHA256), Refresh Token แบบสุ่ม 32 byte,
// และแฮช Refresh Token ด้วย SHA-256 เพื่อเก็บเฉพาะค่าแฮชลงฐานข้อมูล (ไม่เก็บ token จริงใน DB)
// ============================================================================
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Messenger.Domain.Abstractions;
using Messenger.Domain.Entities;
using Messenger.Domain.Options;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Messenger.Api.Infrastructure;

public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _opt = options.Value;
    private readonly JwtSecurityTokenHandler _handler = new();

    // สร้าง JWT Access Token (อายุตาม Jwt:AccessMinutes = 15 นาที) ใส่ claim sub=userId, unique_name=username
    public string CreateAccessToken(User user)
    {
        var now = clock.UtcNow;
        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opt.Key)), SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        var token = new JwtSecurityToken(
            _opt.Issuer, _opt.Audience, claims,
            notBefore: now, expires: now.AddMinutes(_opt.AccessMinutes), signingCredentials: creds);
        return _handler.WriteToken(token);
    }

    // สุ่ม Refresh Token 32 ไบต์ (256-bit) เข้ารหัส Base64Url ส่งให้ client เก็บ
    public string CreateRefreshToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    // แปลง Refresh Token เป็น SHA-256 hex สำหรับเก็บและค้นหาในตาราง refresh_tokens
    public string HashRefreshToken(string refreshToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken))).ToLowerInvariant();
}
