using FaizaCash.Domain;
using FaizaCash.Application;
using FaizaCash.Infrastructure;
using FaizaCash.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaCash.Api;

public static partial class ApiEndpoints
{
static void MapAuth(WebApplication app, IConfiguration configuration)
{
app.MapPost("/api/auth/login", async (LoginDto input, HttpContext ctx, CashDb db, Audit audit, TwoFactor twoFactor) =>
{
    var login = (input.Login ?? "").Trim().ToLowerInvariant();
    var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    var count = await db.LoginAttempts.CountAsync(x => x.Login == login && x.Ip == ip && !x.Succeeded && x.CreatedAt > DateTime.UtcNow.AddMinutes(-15));
    if (count >= 5) return Results.Problem("Вход временно ограничен. Повторите попытку позже.", statusCode: 429);
    await using var loginTx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var user = await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Login\"={login} FOR UPDATE")
        .Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(ctx.RequestAborted);
    var matches = Password.VerifyOrDecoy(input.Password is { Length: <= 256 } ? input.Password : "", user?.PasswordHash);
    var valid = matches && user!.Active;
    if (valid && user!.TotpEnabled)
    {
        // Отдельный счётчик по сотруднику: смена IP не даёт подбирать код, а без пароля сюда не попасть.
        var codeKey = login + "#2fa";
        if (await db.LoginAttempts.CountAsync(x => x.Login == codeKey && !x.Succeeded && x.CreatedAt > DateTime.UtcNow.AddMinutes(-15)) >= 5)
            return Results.Problem("Вход временно ограничен. Повторите попытку позже.", statusCode: 429);
        if (string.IsNullOrWhiteSpace(input.Code))
            return Results.Problem("Введите код из приложения для двухфакторного входа.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_required" });
        if (!twoFactor.Consume(user, input.Code))
        {
            db.LoginAttempts.Add(new() { Login = codeKey, Ip = ip, Succeeded = false });
            await audit.Add(user.Id, "two_factor_failed", "user", null, new { ip });
            await loginTx.CommitAsync(ctx.RequestAborted);
            return Results.Problem("Неверный код подтверждения.", statusCode: 401, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_invalid" });
        }
    }
    db.LoginAttempts.Add(new() { Login = login, Ip = ip, Succeeded = valid }); await db.SaveChangesAsync();
    if (!valid)
    {
        await audit.Add(null, "login_failed", "user", null, new { login, ip });
        await loginTx.CommitAsync(ctx.RequestAborted);
        await Task.Delay(Math.Min(1000, 150 * (count + 1)), ctx.RequestAborted);
        return Results.Problem("Неверный логин или пароль.", statusCode: 401);
    }
    var result = await Tokens.Issue(user!, ctx, db, configuration);
    await audit.Add(user!.Id, "login", "user", null, new { ip });
    await loginTx.CommitAsync(ctx.RequestAborted);
    return Results.Ok(result);
}).RequireRateLimiting("login");
app.MapPost("/api/auth/refresh", async (HttpContext ctx, CashDb db) =>
{
    if (!ctx.Request.Cookies.TryGetValue(Tokens.Cookie, out var raw)) return Results.Problem("Сеанс не найден.", statusCode: 401);
    await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    var old = await db.RefreshTokens.Include(x => x.User).ThenInclude(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(x => x.Hash == Tokens.Hash(raw));
    if (old is not null && old.RevokedAt != null) { await db.RefreshTokens.Where(x=>x.UserId==old.UserId && x.RevokedAt==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedAt,DateTime.UtcNow)); await tx.CommitAsync(); return Results.Problem("Повторное использование сеанса. Выполните вход.",statusCode:401); }
    if (old is null || !old.User.Active || old.ExpiresAt <= DateTime.UtcNow) return Results.Problem("Сеанс недействителен.", statusCode: 401);
    old.RevokedAt = DateTime.UtcNow;
    var response = await Tokens.Issue(old.User, ctx, db, configuration, old);
    await db.SaveChangesAsync();
    await tx.CommitAsync(); return Results.Ok(response);
}).RequireRateLimiting("session");
app.MapPost("/api/auth/logout", [Authorize] async (HttpContext ctx, CashDb db, Audit audit,IConfiguration configuration) =>
{
    if (ctx.Request.Cookies.TryGetValue(Tokens.Cookie, out var raw))
    {
        var token = await db.RefreshTokens.SingleOrDefaultAsync(x => x.Hash == Tokens.Hash(raw) && x.RevokedAt == null);
        if (token is not null) { token.RevokedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
    }
    ctx.Response.Cookies.Delete(Tokens.Cookie, Tokens.Options(ctx,configuration));
    await audit.Add(ctx.UserId(), "logout", "user", null, new { });
    return Results.NoContent();
});
app.MapGet("/api/auth/me", [Authorize] async (HttpContext ctx, CashDb db) => Results.Ok((await db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == ctx.UserId())).Public()));
app.MapPost("/api/auth/change-password", [Authorize] async (PasswordDto input, HttpContext ctx, CashDb db, Audit audit) =>
{
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var u = await db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == ctx.UserId());
    if (!Password.Verify(input.OldPassword ?? "", u.PasswordHash)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
    if (!Password.Valid(input.NewPassword)||input.NewPassword!.Length>256) return Results.Problem("Пароль должен содержать от 10 до 256 символов, буквы и цифры.", statusCode: 400);
    await db.RefreshTokens.Where(x=>x.UserId==u.Id && x.RevokedAt==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RevokedAt,DateTime.UtcNow));
    u.PasswordHash = Password.Hash(input.NewPassword!); u.MustChangePassword = false; u.SessionVersion++; await db.SaveChangesAsync();
    await audit.Add(u.Id, "password_changed", "user", null, new { });
    // Прежние сеансы недействительны, текущий сотрудник сразу получает новый.
    var session = await Tokens.Issue(u, ctx, db, configuration);
    await tx.CommitAsync(ctx.RequestAborted); return Results.Ok(session);
}).RequireRateLimiting("password");
}
}
