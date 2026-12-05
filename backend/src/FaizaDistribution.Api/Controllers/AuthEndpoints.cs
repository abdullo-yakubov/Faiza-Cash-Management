using FaizaDistribution.Domain;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    public sealed record UnlockInput(string? Password);

    /// <summary>Неудач подряд с одного адреса для одного логина и для логина с любых адресов.</summary>
    const int AddressFailureLimit = 5, AccountFailureLimit = 10;

static void MapAuth(WebApplication app)
{
app.MapPost("/api/auth/login", async (LoginDto input, HttpContext ctx, CashDb db, Audit audit, TwoFactor twoFactor, TokenIssuer tokens) =>
{
    // Вход по логину или рабочей почте; оба значения хранятся в нижнем регистре.
    var login = (input.Login ?? "").Trim().ToLowerInvariant();
    if (login.Length > 254 || login.Any(char.IsControl)) login = "";
    var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    var since = DateTime.UtcNow.AddMinutes(-15);
    var count = await db.LoginAttempts.CountAsync(x => x.Login == login && x.Ip == ip && !x.Succeeded && x.CreatedAt > since);
    // Счётчик по учётной записи с любых адресов закрывает распределённый подбор. Он ведётся и для
    // несуществующих логинов, поэтому ответ 429 не раскрывает наличие учётной записи.
    var accountCount = await db.LoginAttempts.CountAsync(x => x.Login == login && !x.Succeeded && x.CreatedAt > since);
    // Защита от намеренной блокировки чужой учётной записи: общий лимит не действует на адрес, с которого этот
    // сотрудник уже успешно входил за 30 дней. Лимит по адресу (count) действует всегда.
    var knownWorkstation = accountCount >= AccountFailureLimit && count < AddressFailureLimit
        && await db.LoginAttempts.AnyAsync(x => x.Login == login && x.Ip == ip && x.Succeeded && x.CreatedAt > DateTime.UtcNow.AddDays(-30));
    if (count >= AddressFailureLimit || (accountCount >= AccountFailureLimit && !knownWorkstation))
    {
        await audit.Add(null, "login_blocked", "user", null, new { login }, new AuditScope(Result: "denied"));
        return Results.Problem("Вход временно ограничен. Повторите попытку позже.", statusCode: 429, extensions: new Dictionary<string, object?> { ["code"] = "login_locked" });
    }
    await using var loginTx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var user = login.Length == 0 ? null : await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Login\"={login} OR \"Email\"={login} ORDER BY (\"Login\"={login}) DESC LIMIT 1 FOR UPDATE")
        .Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(ctx.RequestAborted);
    var matches = Password.VerifyOrDecoy(input.Password is { Length: <= 256 } ? input.Password : "", user?.PasswordHash);
    var valid = matches && user!.Active;
    if (valid && user!.TotpEnabled)
    {
        // Отдельный счётчик по сотруднику: смена IP не даёт подбирать код, а без пароля сюда не попасть.
        var codeKey = user.Login + "#2fa";
        if (await db.LoginAttempts.CountAsync(x => x.Login == codeKey && !x.Succeeded && x.CreatedAt > since) >= 5)
            return Results.Problem("Вход временно ограничен. Повторите попытку позже.", statusCode: 429, extensions: new Dictionary<string, object?> { ["code"] = "login_locked" });
        if (string.IsNullOrWhiteSpace(input.Code))
            return Results.Problem("Введите код из приложения для двухфакторного входа.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_required" });
        if (!twoFactor.Consume(user, input.Code))
        {
            db.LoginAttempts.Add(new() { Login = codeKey, Ip = ip, Succeeded = false });
            await audit.Add(user.Id, "two_factor_failed", "user", null, new { }, new AuditScope(Result: "failed"));
            await loginTx.CommitAsync(ctx.RequestAborted);
            return Results.Problem("Неверный код подтверждения.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_invalid" });
        }
    }
    db.LoginAttempts.Add(new() { Login = login, Ip = ip, Succeeded = valid }); await db.SaveChangesAsync();
    if (!valid)
    {
        // Идентификатор известной учётной записи пишется в журнал только для расследования, наружу ответ одинаков.
        await audit.Add(user?.Id, "login_failed", "user", null, new { login }, new AuditScope(Result: "failed"));
        await loginTx.CommitAsync(ctx.RequestAborted);
        await Task.Delay(Math.Min(1000, 150 * (count + 1)), ctx.RequestAborted);
        return Results.Problem("Неверный логин или пароль.", statusCode: 401);
    }
    var result = await tokens.IssueAsync(user!, ctx);
    await audit.Add(user!.Id, "login", "user", null, new { }, null);
    await loginTx.CommitAsync(ctx.RequestAborted);
    return Results.Ok(result);
}).RequireRateLimiting(RateLimitPolicies.Login);
app.MapPost("/api/auth/refresh", async (HttpContext ctx, CashDb db, Audit audit, TokenIssuer tokens) =>
{
    if (!ctx.Request.Cookies.TryGetValue(Tokens.Cookie, out var raw)) return Results.Problem("Сеанс не найден.", statusCode: 401);
    await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    var old = await db.RefreshTokens.Include(x => x.User).ThenInclude(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(x => x.Hash == Tokens.Hash(raw));
    if (old is not null && old.RevokedAt != null)
    {
        // Повтор отозванного токена означает его кражу: завершаются все сеансы сотрудника.
        await Sessions.RevokeAll(db, old.User, "refresh_reuse");
        await audit.Add(old.UserId, "refresh_token_reuse", "user", null, new { sessionId = old.SessionId }, new AuditScope(Result: "denied"));
        await tx.CommitAsync();
        return Results.Problem("Повторное использование сеанса. Выполните вход.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "session_revoked" });
    }
    if (old is null || !old.User.Active || old.ExpiresAt <= DateTime.UtcNow) return Results.Problem("Сеанс недействителен.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "session_revoked" });
    var session = old.SessionId is { } sid ? await db.Sessions.SingleOrDefaultAsync(x => x.Id == sid) : null;
    if (session is null || !Sessions.IsAlive(session, DateTime.UtcNow)) return Results.Problem("Сеанс завершён. Выполните вход.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "session_revoked" });
    // Заблокированное рабочее место не получает новых токенов: сначала подтверждение личности (/api/auth/unlock).
    var idleMinutes = await db.Organizations.AsNoTracking().Select(x => x.IdleLockMinutes).SingleAsync();
    if (Sessions.IsLocked(session, idleMinutes, DateTime.UtcNow)) return Results.Problem("Рабочее место заблокировано. Подтвердите личность, чтобы продолжить.", statusCode: 423, extensions: new Dictionary<string, object?> { ["code"] = "session_locked" });
    old.RevokedAt = DateTime.UtcNow;
    var response = await tokens.IssueAsync(old.User, ctx, old, session);
    await db.SaveChangesAsync();
    await tx.CommitAsync(); return Results.Ok(response);
}).RequireRateLimiting(RateLimitPolicies.Session);
app.MapPost("/api/auth/logout", [Authorize] async (HttpContext ctx, CashDb db, Audit audit, TokenIssuer tokens) =>
{
    if (ctx.SessionId() is { } sid) await Sessions.Revoke(db, sid, "logout", ctx.RequestAborted);
    if (ctx.Request.Cookies.TryGetValue(Tokens.Cookie, out var raw))
    {
        var token = await db.RefreshTokens.SingleOrDefaultAsync(x => x.Hash == Tokens.Hash(raw) && x.RevokedAt == null);
        if (token is not null) { token.RevokedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
    }
    ctx.Response.Cookies.Delete(Tokens.Cookie, tokens.CookieOptions(ctx));
    await audit.Add(ctx.UserId(), "logout", "user", null, new { });
    return Results.NoContent();
});
app.MapGet("/api/auth/me", [Authorize] async (HttpContext ctx, CashDb db) => Results.Ok((await db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == ctx.UserId())).Public()));
app.MapPost("/api/auth/change-password", [Authorize] async (PasswordDto input, HttpContext ctx, CashDb db, Audit audit, RecoveryMail mail, TokenIssuer tokens) =>
{
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var u = await db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == ctx.UserId());
    if (!Password.Verify(input.OldPassword ?? "", u.PasswordHash))
    {
        await audit.Add(u.Id, "password_change_failed", "user", null, new { }, new AuditScope(Result: "failed"));
        await tx.CommitAsync(ctx.RequestAborted);
        return Results.Problem("Неверный текущий пароль.", statusCode: 400);
    }
    if (!Password.Valid(input.NewPassword)||input.NewPassword!.Length>256) return Results.Problem("Пароль должен содержать от 10 до 256 символов, буквы и цифры.", statusCode: 400);
    if (Password.Verify(input.NewPassword, u.PasswordHash)) return Results.Problem("Новый пароль должен отличаться от текущего.", statusCode: 400);
    u.PasswordHash = Password.Hash(input.NewPassword!); u.MustChangePassword = false;
    await Sessions.RevokeAll(db, u, "password_changed", ctx.RequestAborted);
    await audit.Add(u.Id, "password_changed", "user", null, new { });
    // Прежние сеансы недействительны, текущий сотрудник сразу получает новый.
    var session = await tokens.IssueAsync(u, ctx);
    await tx.CommitAsync(ctx.RequestAborted);
    mail.Enqueue(new MailJob("password_changed", UserId: u.Id));
    return Results.Ok(session);
}).RequireRateLimiting(RateLimitPolicies.Password);

// --- Сеансы и блокировка рабочего места ---
app.MapGet("/api/auth/session", [Authorize] async (HttpContext ctx, CashDb db) =>
{
    var sid = ctx.SessionId() ?? throw new BusinessException("Сеанс не найден.", 401);
    var org = await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
    var session = await db.Sessions.AsNoTracking().SingleAsync(x => x.Id == sid, ctx.RequestAborted);
    var now = DateTime.UtcNow;
    return Results.Ok(new { id = session.Id, locked = Sessions.IsLocked(session, org.IdleLockMinutes, now), lockedAt = session.LockedAt is { } at ? Sessions.Utc(at) : (DateTimeOffset?)null,
        idleLockSeconds = org.IdleLockMinutes * 60, lastActivityAt = Sessions.Utc(session.LastActivityAt), absoluteExpiresAt = Sessions.Utc(session.AbsoluteExpiresAt), serverTimeUtc = DateTimeOffset.UtcNow });
});
// Отметка активности пользователя (клавиатура, мышь) без других запросов. Фоновый опрос её не вызывает.
app.MapPost("/api/auth/session/activity", [Authorize] () => Results.NoContent());
app.MapPost("/api/auth/lock", [Authorize] async (HttpContext ctx, CashDb db, Audit audit) =>
{
    var sid = ctx.SessionId() ?? throw new BusinessException("Сеанс не найден.", 401);
    var now = DateTime.UtcNow;
    var changed = await db.Sessions.Where(x => x.Id == sid && x.LockedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedAt, now), ctx.RequestAborted);
    if (changed > 0) await audit.Add(ctx.UserId(), "session_locked", "user", null, new { sessionId = sid, manual = true });
    return Results.NoContent();
});
app.MapPost("/api/auth/unlock", [Authorize] async (UnlockInput input, HttpContext ctx, CashDb db, Audit audit) =>
{
    var sid = ctx.SessionId() ?? throw new BusinessException("Сеанс не найден.", 401);
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var session = await db.Sessions.FromSqlInterpolated($"SELECT * FROM \"Sessions\" WHERE \"Id\"={sid} FOR UPDATE").SingleAsync(ctx.RequestAborted);
    if (!Sessions.IsAlive(session, DateTime.UtcNow)) return Results.Problem("Сеанс завершён. Выполните вход.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "session_revoked" });
    var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == ctx.UserId(), ctx.RequestAborted);
    if (!CheckPassword(input.Password, user))
    {
        session.UnlockFailures++;
        // Пять неверных паролей подряд завершают сеанс: дальше нужен полный вход со вторым фактором.
        if (session.UnlockFailures >= 5) { session.RevokedAt = DateTime.UtcNow; session.RevokeReason = "unlock_failures"; }
        await db.SaveChangesAsync(ctx.RequestAborted);
        await audit.Add(user.Id, "session_unlock_failed", "user", null, new { sessionId = sid, session.UnlockFailures }, new AuditScope(Result: "failed"));
        await tx.CommitAsync(ctx.RequestAborted);
        if (session.RevokedAt is not null) await Sessions.Revoke(db, sid, "unlock_failures", ctx.RequestAborted);
        return session.RevokedAt is not null
            ? Results.Problem("Сеанс завершён после неудачных попыток. Выполните вход.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "session_revoked" })
            : Results.Problem("Неверный пароль.", statusCode: 400, extensions: new Dictionary<string, object?> { ["code"] = "unlock_invalid" });
    }
    (session.LockedAt, session.UnlockFailures, session.LastActivityAt) = (null, 0, DateTime.UtcNow);
    await db.SaveChangesAsync(ctx.RequestAborted);
    await audit.Add(user.Id, "session_unlocked", "user", null, new { sessionId = sid });
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.NoContent();
}).RequireRateLimiting(RateLimitPolicies.Password);
app.MapGet("/api/auth/sessions", [Authorize] async (HttpContext ctx, CashDb db) =>
{
    var org = await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
    var now = DateTime.UtcNow;
    var rows = await db.Sessions.AsNoTracking().Where(x => x.UserId == ctx.UserId() && x.RevokedAt == null && x.AbsoluteExpiresAt > now).OrderByDescending(x => x.LastActivityAt).ToListAsync(ctx.RequestAborted);
    return Results.Ok(rows.Select(x => Sessions.View(x, ctx.SessionId(), org.IdleLockMinutes, now)));
});
app.MapDelete("/api/auth/sessions/{id:guid}", [Authorize] async (Guid id, HttpContext ctx, CashDb db, Audit audit) =>
{
    if (!await db.Sessions.AnyAsync(x => x.Id == id && x.UserId == ctx.UserId(), ctx.RequestAborted)) return Results.NotFound();
    await Sessions.Revoke(db, id, "revoked_by_user", ctx.RequestAborted);
    await audit.Add(ctx.UserId(), "session_revoked", "user", null, new { sessionId = id });
    return Results.NoContent();
});
app.MapPost("/api/auth/sessions/revoke-others", [Authorize] async (HttpContext ctx, CashDb db, Audit audit) =>
{
    var current = ctx.SessionId();
    var ids = await db.Sessions.Where(x => x.UserId == ctx.UserId() && x.RevokedAt == null && x.Id != current).Select(x => x.Id).ToListAsync(ctx.RequestAborted);
    foreach (var id in ids) await Sessions.Revoke(db, id, "revoked_by_user", ctx.RequestAborted);
    await audit.Add(ctx.UserId(), "session_revoked", "user", null, new { count = ids.Count, others = true });
    return Results.Ok(new { revoked = ids.Count });
});
app.MapGet("/api/auth/login-history", [Authorize] async (HttpContext ctx, CashDb db, int limit = 30) =>
{
    var actions = new[] { "login", "login_failed", "logout", "login_new_device", "two_factor_failed", "session_locked", "session_unlocked", "session_unlock_failed", "password_changed", "password_recovered", "refresh_token_reuse" };
    var rows = await db.AuditEvents.AsNoTracking().Where(x => x.UserId == ctx.UserId() && actions.Contains(x.Action)).OrderByDescending(x => x.Id).Take(Math.Clamp(limit, 1, 100))
        .Select(x => new { x.Id, x.Action, x.Result, timestampUtc = x.CreatedAt, x.IpAddress, x.UserAgent }).ToListAsync(ctx.RequestAborted);
    return Results.Ok(rows.Select(x => new { x.Id, x.Action, x.Result, timestampUtc = Sessions.Utc(x.timestampUtc), x.IpAddress, x.UserAgent }));
});

// Серверное время: клиент не может подменить дату документа настройками своего компьютера.
app.MapGet("/api/time", (TimeProvider clock) =>
{
    var utc = clock.GetUtcNow();
    var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe");
    var local = TimeZoneInfo.ConvertTime(utc, zone);
    return Results.Ok(new { utc, timeZone = "Asia/Dushanbe", offsetMinutes = (int)zone.GetUtcOffset(utc).TotalMinutes, local = local.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture), today = DateOnly.FromDateTime(local.DateTime) });
});
}
}
