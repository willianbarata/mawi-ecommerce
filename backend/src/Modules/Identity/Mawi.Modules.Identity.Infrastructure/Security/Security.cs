using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Domain.Users;
using Mawi.SharedKernel.Time;
using Mawi.Web.Auth;

namespace Mawi.Modules.Identity.Infrastructure.Security;

/// <summary>PBKDF2 do ASP.NET Core Identity (docs/10 §9), com rehash transparente quando o algoritmo evoluir.</summary>
internal sealed class AspNetPasswordHasher : IPasswordHasher
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Subject = new();

    public string Hash(string secret) => Hasher.HashPassword(Subject, secret);

    public bool Verify(string hash, string secret) =>
        Hasher.VerifyHashedPassword(Subject, hash, secret) is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
}

internal sealed class JwtTokenIssuer(IOptions<JwtOptions> options, IClock clock) : ITokenIssuer
{
    public const string StepUpType = "step_up";
    public static readonly TimeSpan StepUpLifetime = TimeSpan.FromMinutes(2);

    private JwtOptions Jwt => options.Value;

    private SigningCredentials Credentials => new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Jwt.SigningKey)), SecurityAlgorithms.HmacSha256);

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(30);

    public IssuedAccessToken IssueAccessToken(UserId userId, string name, Guid tenantId, IReadOnlyCollection<string> permissions, bool mfaVerified = false)
    {
        var claims = new List<Claim>
        {
            new(MawiClaims.UserId, userId.Value.ToString()),
            new(MawiClaims.TenantId, tenantId.ToString()),
            new("name", name),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
        };
        if (mfaVerified)
        {
            claims.Add(new Claim(MawiClaims.AuthenticationMethod, MawiClaims.MfaAuthenticationMethod));
        }

        claims.AddRange(permissions.Select(p => new Claim(MawiClaims.Permission, p)));
        return Write(claims, TimeSpan.FromMinutes(Jwt.AccessTokenMinutes), Jwt.Audience);
    }

    public (string Token, string Hash) NewRefreshToken()
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        return (token, HashRefreshToken(token));
    }

    public string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public IssuedAccessToken IssueStepUpToken(UserId supervisorId, Guid tenantId, string permission) =>
        Write(
            [
                new(MawiClaims.UserId, supervisorId.Value.ToString()),
                new(MawiClaims.TenantId, tenantId.ToString()),
                new(MawiClaims.Permission, permission),
                new("typ", StepUpType),
            ],
            StepUpLifetime,
            Jwt.Audience + ":step-up");

    public StepUpClaims? ValidateStepUpToken(string token)
    {
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        try
        {
            var principal = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidIssuer = Jwt.Issuer,
                ValidAudience = Jwt.Audience + ":step-up",
                IssuerSigningKey = Credentials.Key,
                ClockSkew = TimeSpan.FromSeconds(5),
            }, out _);

            if (principal.FindFirst("typ")?.Value != StepUpType)
            {
                return null;
            }

            return new StepUpClaims(
                Guid.Parse(principal.FindFirst(MawiClaims.UserId)!.Value),
                principal.FindFirst(MawiClaims.Permission)!.Value,
                Guid.Parse(principal.FindFirst(MawiClaims.TenantId)!.Value));
        }
        catch (SecurityTokenException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private IssuedAccessToken Write(IEnumerable<Claim> claims, TimeSpan lifetime, string audience)
    {
        var now = clock.UtcNow;
        var expires = now.Add(lifetime);
        var token = new JwtSecurityToken(Jwt.Issuer, audience, claims, now.UtcDateTime, expires.UtcDateTime, Credentials);
        return new IssuedAccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
