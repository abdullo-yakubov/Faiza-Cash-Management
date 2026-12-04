using FaizaDistribution.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Сеансы входа. Состояние хранится на сервере: блокировка, отзыв и предельный срок проверяются
/// при каждом запросе, поэтому токен заблокированного или отозванного сеанса не изменяет данные.
/// </summary>
public static class Sessions
{
    /// <summary>Запросы с этим заголовком (фоновый опрос) не продлевают активность сеанса.</summary>
    public const string BackgroundHeader = "X-Faiza-Background";

    public static async Task<UserSession> Start(User user, HttpContext ctx, CashDb db)
    {
        var org = await db.Organizations.AsNoTracking().SingleAsync();
        var agent = ctx.Request.Headers.UserAgent.ToString();
        agent = agent[..Math.Min(agent.Length, 300)];
        var device = Tokens.Hash(agent);
        var known = await db.Sessions.AnyAsync(x => x.UserId == user.Id && x.DeviceHash == device);
        var now = DateTime.UtcNow;
        var session = new UserSession
        {
            UserId = user.Id, CreatedAt = now, LastActivityAt = now, AbsoluteExpiresAt = now.AddHours(org.SessionAbsoluteHours),
            IpAddress = ctx.Connection.RemoteIpAddress?.ToString() ?? "", UserAgent = agent, DeviceHash = device
        };
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        if (!known && await db.Sessions.CountAsync(x => x.UserId == user.Id) > 1)
            await new Audit(db).Add(user.Id, "login_new_device", "user", null, new { sessionId = session.Id, userAgent = agent });
        return session;
    }

    /// <summary>Отзывает все сеансы и refresh-токены сотрудника и повышает версию сеанса для уже выданных JWT.</summary>
    public static async Task RevokeAll(CashDb db, User user, string reason, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        user.SessionVersion++;
        await db.RefreshTokens.Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
        await db.Sessions.Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevokeReason, reason), ct);
        await db.SaveChangesAsync(ct);
    }

    public static async Task Revoke(CashDb db, Guid sessionId, string reason, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        await db.Sessions.Where(x => x.Id == sessionId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevokeReason, reason), ct);
        await db.RefreshTokens.Where(x => x.SessionId == sessionId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
    }

    /// <summary>Сеанс считается заблокированным вручную или после простоя дольше установленного интервала.</summary>
    public static bool IsLocked(UserSession session, int idleMinutes, DateTime now) =>
        session.LockedAt is not null || now - session.LastActivityAt > TimeSpan.FromMinutes(idleMinutes);

    public static bool IsAlive(UserSession session, DateTime now) =>
        session.RevokedAt is null && session.AbsoluteExpiresAt > now;

    public static object View(UserSession x, Guid? current, int idleMinutes, DateTime now) => new
    {
        x.Id, current = x.Id == current, createdAt = Utc(x.CreatedAt), lastActivityAt = Utc(x.LastActivityAt), absoluteExpiresAt = Utc(x.AbsoluteExpiresAt),
        locked = IsLocked(x, idleMinutes, now), x.IpAddress, x.UserAgent
    };

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
