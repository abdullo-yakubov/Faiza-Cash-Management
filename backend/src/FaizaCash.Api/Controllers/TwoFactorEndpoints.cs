using Microsoft.Extensions.Options;
using FaizaDistribution.Infrastructure.Settings;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    public sealed record TwoFactorInput(string? Password, string? Code);
    public sealed record IdentityConfirmInput(string? Password, string? Reason);

    static void MapTwoFactor(WebApplication app)
    {
        app.MapGet("/api/auth/2fa", [Authorize] async (HttpContext ctx, CashDb db, IOptions<SecuritySettings> security) =>
        {
            var user = await db.Users.AsNoTracking().Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == ctx.UserId(), ctx.RequestAborted);
            return Results.Ok(new { enabled = user.TotpEnabled, recoveryCodesLeft = user.RecoveryCodes.Length, pendingSetup = !user.TotpEnabled && user.TotpSecret != null,
                required = TwoFactor.SetupRequired(security.Value, false, user.UserRoles.Select(x => x.Role.Code)) });
        });

        // Новый секрет: QR-код строится на клиенте из otpauth-URI, ручной ввод — по полю secret.
        app.MapPost("/api/auth/2fa/setup", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (user!.TotpEnabled) return Results.Problem("Двухфакторный вход уже включён.", statusCode: 409);
            if (!CheckPassword(input.Password, user)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
            var (secret, uri) = twoFactor.Begin(user);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_setup_started", "user", null, new { });
            await tx.CommitAsync(ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { secret, uri, issuer = "Faiza Cash", account = user.Login, digits = 6, period = 30, algorithm = "SHA1" });
        }).RequireRateLimiting(RateLimitPolicies.Login);

        app.MapPost("/api/auth/2fa/enable", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit, TokenIssuer tokens) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (user!.TotpEnabled) return Results.Problem("Двухфакторный вход уже включён.", statusCode: 409);
            if (await TooManySecondFactorFailures(db, user)) return Results.Problem("Слишком много неверных кодов. Повторите позже.", statusCode: 429);
            if (!twoFactor.Consume(user, input.Code))
            {
                db.LoginAttempts.Add(new() { Login = user.Login + "#2fa", Ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", Succeeded = false });
                await db.SaveChangesAsync(ctx.RequestAborted);
                await tx.CommitAsync(ctx.RequestAborted);
                return Results.Problem("Неверный код подтверждения.", statusCode: 400, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_invalid" });
            }
            var recoveryCodes = TwoFactor.Enable(user);
            await Sessions.RevokeAll(db, user, "two_factor_enabled", ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_enabled", "user", null, new { });
            var session = await tokens.IssueAsync(user, ctx);
            await tx.CommitAsync(ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { session, recoveryCodes });
        }).RequireRateLimiting(RateLimitPolicies.Login);

        app.MapPost("/api/auth/2fa/recovery-codes", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (!user!.TotpEnabled) return Results.Problem("Двухфакторный вход не включён.", statusCode: 409);
            if (!CheckPassword(input.Password, user)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
            if (!twoFactor.Consume(user, input.Code)) return Results.Problem("Неверный код подтверждения.", statusCode: 400, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_invalid" });
            var codes = TwoFactor.Enable(user);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_recovery_codes_regenerated", "user", null, new { count = codes.Length });
            await tx.CommitAsync(ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { recoveryCodes = codes });
        }).RequireRateLimiting(RateLimitPolicies.Login);

        // Отключение (например, смена телефона) требует пароль и действующий код. Если 2FA обязательна,
        // сотрудник сразу попадёт в ограниченный сеанс настройки и подключит новое устройство.
        app.MapPost("/api/auth/2fa/disable", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit, TokenIssuer tokens) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (!user!.TotpEnabled) return Results.Problem("Двухфакторный вход не включён.", statusCode: 409);
            if (!CheckPassword(input.Password, user)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
            if (!twoFactor.Consume(user, input.Code)) return Results.Problem("Неверный код подтверждения.", statusCode: 400, extensions: new Dictionary<string, object?> { ["code"] = "two_factor_invalid" });
            TwoFactor.Disable(user);
            await Sessions.RevokeAll(db, user, "two_factor_disabled", ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_disabled", "user", null, new { });
            var session = await tokens.IssueAsync(user, ctx);
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { session });
        }).RequireRateLimiting(RateLimitPolicies.Login);

        // Сотрудник потерял телефон и резервные коды. Администратор подтверждает свою личность паролем,
        // указывает основание (проверка личности сотрудника), а событие попадает в журнал безопасности.
        app.MapPost("/api/users/{id:guid}/two-factor-reset", [Authorize(Roles = Admin)] async (Guid id, IdentityConfirmInput? input, HttpContext ctx, CashDb db, Audit audit) =>
        {
            if (id == ctx.UserId()) return Results.Problem("Собственный двухфакторный вход отключается в настройках.", statusCode: 400);
            var reason = input?.Reason?.Trim();
            var admin = await db.Users.AsNoTracking().SingleAsync(x => x.Id == ctx.UserId(), ctx.RequestAborted);
            if (!CheckPassword(input?.Password, admin))
            {
                await audit.Add(ctx.UserId(), "two_factor_reset_denied", "user", null, new { userId = id }, new AuditScope(Result: "denied"));
                return Results.Problem("Подтвердите действие своим паролем.", statusCode: 400, extensions: new Dictionary<string, object?> { ["code"] = "identity_confirmation_required" });
            }
            if (string.IsNullOrEmpty(reason) || reason.Length > 500 || reason.Contains('\0')) return Results.Problem("Укажите основание сброса (до 500 символов).", statusCode: 400);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, id, ctx.RequestAborted);
            if (user is null) return Results.NotFound();
            TwoFactor.Disable(user);
            await Sessions.RevokeAll(db, user, "two_factor_reset", ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "two_factor_reset", "user", null, new { userId = id }, new AuditScope(Reason: reason));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicies.Password);
    }

    private static async Task<bool> TooManySecondFactorFailures(CashDb db, User user)
    {
        var since = DateTime.UtcNow.AddMinutes(-15);
        var key = user.Login + "#2fa";
        return await db.LoginAttempts.CountAsync(x => x.Login == key && !x.Succeeded && x.CreatedAt > since) >= 5;
    }

    private static bool CheckPassword(string? password, User user) => password is { Length: <= 256 } && Password.Verify(password, user.PasswordHash);

    private static Task<User?> LockUser(CashDb db, Guid id, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\"={id} FOR UPDATE")
            .Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(ct);
}
