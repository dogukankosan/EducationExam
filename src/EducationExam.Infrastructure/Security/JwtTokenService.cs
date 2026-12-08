using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EducationExam.Application.Abstractions.Security;
using EducationExam.Application.Abstractions.Time;
using EducationExam.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EducationExam.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty; // base64, min 32 bytes (appsettings.Production.json / user-secrets)
    public int AccessTokenMinutes { get; set; } = 45;

    public SymmetricSecurityKey GetSecurityKey() => new(Convert.FromBase64String(SigningKey));
}

public static class AppClaims
{
    public const string UserId = JwtRegisteredClaimNames.Sub;
    public const string UserName = JwtRegisteredClaimNames.UniqueName;
    public const string Role = "role";
    public const string SecurityStamp = "sst";
    public const string MustChangePassword = "pwc";
}

public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken CreateAccessToken(User user)
    {
        var nowUtc = clock.UtcNow;
        var expiresUtc = nowUtc.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(AppClaims.UserId, user.Id.ToString()),
            new(AppClaims.UserName, user.UserName),
            new(AppClaims.Role, user.Role.ToString()),
            new(AppClaims.SecurityStamp, user.SecurityStamp.ToString("N")),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (user.MustChangePassword)
            claims.Add(new Claim(AppClaims.MustChangePassword, "1"));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = nowUtc.UtcDateTime,
            NotBefore = nowUtc.UtcDateTime,
            Expires = expiresUtc.UtcDateTime,
            SigningCredentials = new SigningCredentials(_options.GetSecurityKey(), SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(claims)
        };

        var token = _handler.CreateToken(descriptor);
        return new AccessToken(token, TimeZoneInfo.ConvertTime(expiresUtc, clock.TimeZone));
    }

    public GeneratedRefreshToken GenerateRefreshToken()
    {
        var raw = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        return new GeneratedRefreshToken(raw, HashToken(raw));
    }

    public byte[] HashToken(string rawToken) => SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
}
