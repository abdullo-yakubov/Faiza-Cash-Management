using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Http;
using FaizaDistribution.Infrastructure.Settings;
using FaizaDistribution.Domain;
using FaizaDistribution.Application;
namespace FaizaDistribution.Infrastructure;
public class Audit(CashDb db)
{
    /// <summary>Добавляет бизнес-событие в текущую транзакцию: событие фиксируется вместе с изменением или не фиксируется вовсе.</summary>
    public async Task Add(Guid? user, string action, string entity, long? id, object data, AuditScope? scope = null)
    {
        db.AuditEvents.Add(Build(db.Actor?.Context, user, action, entity, id, data, scope));
        await db.SaveChangesAsync();
    }

    public static AuditEvent Build(AuditContext? context, Guid? user, string action, string entity, long? id, object data, AuditScope? scope = null)
    {
        var row = new AuditEvent { UserId = user, Action = action, Entity = entity, EntityId = id, Details = System.Text.Json.JsonSerializer.Serialize(data),
            CashboxId = scope?.CashboxId ?? (entity is "cashbox" ? id : null), ShiftId = scope?.ShiftId ?? (entity is "shift" ? id : null),
            BranchId = scope?.BranchId ?? (entity is "branch" ? id : null), Reason = scope?.Reason is { } reason ? reason[..Math.Min(reason.Length, 500)] : null, Result = scope?.Result ?? "success" };
        context?.ApplyTo(row);
        return row;
    }
}
public static class Password { private static readonly string Decoy = Hash(Guid.NewGuid().ToString("N")); /* Неизвестный логин проверяется так же долго, как существующий. */ public static bool VerifyOrDecoy(string s, string? stored) => Verify(s, stored ?? Decoy) && stored is not null; public static bool Valid(string? s) => s is { Length: >= 10 } && s.Any(char.IsLetter) && s.Any(char.IsDigit); public static string Hash(string s) { var salt = RandomNumberGenerator.GetBytes(16); var hash = Rfc2898DeriveBytes.Pbkdf2(s, salt, 600000, HashAlgorithmName.SHA512, 32); return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}"; } public static bool Verify(string s, string stored) { try { var p = stored.Split(':'); var test = Rfc2898DeriveBytes.Pbkdf2(s, Convert.FromBase64String(p[0]), 600000, HashAlgorithmName.SHA512, 32); return CryptographicOperations.FixedTimeEquals(test, Convert.FromBase64String(p[1])); } catch { return false; } } }
public static class Tokens
{
    public const string Cookie = "faiza_refresh";
    private const string CookiePath = "/api/auth";
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(7);

    public static CookieOptions Options(HttpContext context, RefreshCookieSettings settings)
    {
        if (!Enum.TryParse<SameSiteMode>(settings.SameSite, true, out var sameSite) || !Enum.IsDefined(sameSite) || sameSite == SameSiteMode.Unspecified)
            throw new InvalidOperationException("RefreshCookie:SameSite must be Strict, Lax, or None.");
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = settings.Secure ?? context.Request.IsHttps,
            SameSite = sameSite,
            Path = CookiePath,
            MaxAge = CookieLifetime,
        };
    }

    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
