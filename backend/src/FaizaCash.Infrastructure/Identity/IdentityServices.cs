using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using FaizaCash.Domain;
using FaizaCash.Application;
namespace FaizaCash.Infrastructure;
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
    public static CookieOptions Options(HttpContext context,IConfiguration configuration)
    {
        var value=configuration["RefreshCookie:SameSite"]??"Strict";
        if(!Enum.TryParse<SameSiteMode>(value,true,out var sameSite)||!Enum.IsDefined(sameSite)||sameSite==SameSiteMode.Unspecified)
            throw new InvalidOperationException("RefreshCookie:SameSite must be Strict, Lax, or None.");
        return new CookieOptions
        {
            HttpOnly=true,
            Secure=configuration.GetValue<bool?>("RefreshCookie:Secure")??context.Request.IsHttps,
            SameSite=sameSite,
            Path="/api/auth",
            MaxAge=TimeSpan.FromDays(7)
        };
    }
    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    /// <summary>Выдаёт пару токенов. Без сеанса создаётся новый (вход, смена пароля, включение 2FA).</summary>
    public static async Task<object> Issue(User user,HttpContext ctx,CashDb db,IConfiguration cfg,RefreshToken? old=null,UserSession? session=null)
    {
        session??=await Sessions.Start(user,ctx,db);
        var raw=Convert.ToHexString(RandomNumberGenerator.GetBytes(48));
        var refresh=new RefreshToken{UserId=user.Id,Hash=Hash(raw),ExpiresAt=session.AbsoluteExpiresAt<DateTime.UtcNow.AddDays(7)?session.AbsoluteExpiresAt:DateTime.UtcNow.AddDays(7),SessionId=session.Id};
        db.RefreshTokens.Add(refresh);
        if(old is not null)old.ReplacedBy=refresh.Id;
        await db.SaveChangesAsync();
        ctx.Response.Cookies.Append(Cookie,raw,Options(ctx,cfg));
        var claims=new List<Claim>{new(ClaimTypes.NameIdentifier,user.Id.ToString()), new("session_version", user.SessionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)), new("sid", session.Id.ToString())};
        claims.AddRange(user.UserRoles.Select(x=>new Claim(ClaimTypes.Role,x.Role.Code)));
        var issuer=cfg["Jwt:Issuer"]??"FaizaCash";
        var audience=cfg["Jwt:Audience"]??"FaizaCash";
        var t=new JwtSecurityToken(issuer,audience,claims,expires:DateTime.UtcNow.AddMinutes(15),signingCredentials:new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!)),SecurityAlgorithms.HmacSha256));
        var org=await db.Organizations.AsNoTracking().SingleAsync();
        return new{accessToken=new JwtSecurityTokenHandler().WriteToken(t),expiresIn=900,user=user.Public(),twoFactorSetupRequired=TwoFactor.SetupRequired(cfg,user.TotpEnabled,user.UserRoles.Select(x=>x.Role.Code)),
            session=new{id=session.Id,locked=session.LockedAt!=null,idleLockSeconds=org.IdleLockMinutes*60,absoluteExpiresAt=new DateTimeOffset(DateTime.SpecifyKind(session.AbsoluteExpiresAt,DateTimeKind.Utc))}};
    }
}
