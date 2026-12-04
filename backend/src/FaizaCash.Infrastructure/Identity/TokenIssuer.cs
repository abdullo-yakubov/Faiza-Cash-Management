using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FaizaDistribution.Infrastructure;

/// <summary>Issues the access token (JWT) and the rotating refresh cookie of a sign-in session.</summary>
public sealed class TokenIssuer(
    CashDb db,
    IOptions<JwtSettings> jwt,
    IOptions<RefreshCookieSettings> cookie,
    IOptions<SecuritySettings> security)
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);
    private const int RefreshTokenBytes = 48;

    public CookieOptions CookieOptions(HttpContext context) => Tokens.Options(context, cookie.Value);

    /// <summary>Issues a token pair. Without a session a new one is started (sign-in, password change, 2FA setup).</summary>
    public async Task<object> IssueAsync(User user, HttpContext context, RefreshToken? old = null, UserSession? session = null)
    {
        session ??= await Sessions.Start(user, context, db);
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(RefreshTokenBytes));
        var refreshLimit = DateTime.UtcNow.Add(RefreshTokenLifetime);
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            Hash = Tokens.Hash(raw),
            ExpiresAt = session.AbsoluteExpiresAt < refreshLimit ? session.AbsoluteExpiresAt : refreshLimit,
            SessionId = session.Id,
        };
        db.RefreshTokens.Add(refresh);
        if (old is not null) old.ReplacedBy = refresh.Id;
        await db.SaveChangesAsync();
        context.Response.Cookies.Append(Tokens.Cookie, raw, CookieOptions(context));

        var roles = user.UserRoles.Select(x => x.Role.Code).ToArray();
        var organization = await db.Organizations.AsNoTracking().SingleAsync();
        return new
        {
            accessToken = CreateAccessToken(user, session, roles),
            expiresIn = (int)AccessTokenLifetime.TotalSeconds,
            user = user.Public(),
            twoFactorSetupRequired = TwoFactor.SetupRequired(security.Value, user.TotpEnabled, roles),
            session = new
            {
                id = session.Id,
                locked = session.LockedAt != null,
                idleLockSeconds = organization.IdleLockMinutes * 60,
                absoluteExpiresAt = new DateTimeOffset(DateTime.SpecifyKind(session.AbsoluteExpiresAt, DateTimeKind.Utc)),
            },
        };
    }

    private string CreateAccessToken(User user, UserSession session, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new("session_version", user.SessionVersion.ToString(CultureInfo.InvariantCulture)),
            new("sid", session.Id.ToString()),
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var settings = jwt.Value;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key!));
        var token = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            expires: DateTime.UtcNow.Add(AccessTokenLifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
