using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

public static partial class ApiEndpoints
{
    public sealed record TwoFactorInput(string? Password, string? Code);

    static void MapTwoFactor(WebApplication app, IConfiguration configuration)
    {
        app.MapGet("/api/auth/2fa", [Authorize] async (HttpContext ctx, CashDb db) =>
        {
            var user = await db.Users.AsNoTracking().SingleAsync(x => x.Id == ctx.UserId(), ctx.RequestAborted);
            return Results.Ok(new { enabled = user.TotpEnabled, recoveryCodesLeft = user.RecoveryCodes.Length });
        });

        app.MapPost("/api/auth/2fa/setup", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (user!.TotpEnabled) return Results.Problem("Двухфакторный вход уже включён.", statusCode: 409);
            if (!CheckPassword(input.Password, user)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
            var (secret, uri) = twoFactor.Begin(user);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await tx.CommitAsync(ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { secret, uri });
        }).RequireRateLimiting("login");

        app.MapPost("/api/auth/2fa/enable", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (user!.TotpEnabled) return Results.Problem("Двухфакторный вход уже включён.", statusCode: 409);
            if (!twoFactor.Consume(user, input.Code)) return Results.Problem("Неверный код подтверждения.", statusCode: 400);
            var recoveryCodes = TwoFactor.Enable(user);
            await EndSessions(db, user, ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_enabled", "user", null, new { });
            var session = await Tokens.Issue(user, ctx, db, configuration);
            await tx.CommitAsync(ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { session, recoveryCodes });
        }).RequireRateLimiting("login");

        app.MapPost("/api/auth/2fa/disable", [Authorize] async (TwoFactorInput input, HttpContext ctx, CashDb db, TwoFactor twoFactor, Audit audit) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, ctx.UserId(), ctx.RequestAborted);
            if (!user!.TotpEnabled) return Results.Problem("Двухфакторный вход не включён.", statusCode: 409);
            if (!CheckPassword(input.Password, user)) return Results.Problem("Неверный текущий пароль.", statusCode: 400);
            if (!twoFactor.Consume(user, input.Code)) return Results.Problem("Неверный код подтверждения.", statusCode: 400);
            TwoFactor.Disable(user);
            await EndSessions(db, user, ctx.RequestAborted);
            await audit.Add(user.Id, "two_factor_disabled", "user", null, new { });
            var session = await Tokens.Issue(user, ctx, db, configuration);
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { session });
        }).RequireRateLimiting("login");

        // Сотрудник потерял телефон и резервные коды: администратор снимает второй фактор.
        app.MapPost("/api/users/{id:guid}/two-factor-reset", [Authorize(Roles = Admin)] async (Guid id, HttpContext ctx, CashDb db, Audit audit) =>
        {
            if (id == ctx.UserId()) return Results.Problem("Собственный двухфакторный вход отключается в настройках.", statusCode: 400);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var user = await LockUser(db, id, ctx.RequestAborted);
            if (user is null) return Results.NotFound();
            TwoFactor.Disable(user);
            await EndSessions(db, user, ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "two_factor_reset", "user", null, new { userId = id });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.NoContent();
        });
    }

    private static bool CheckPassword(string? password, User user) => password is { Length: <= 256 } && Password.Verify(password, user.PasswordHash);

    private static Task<User?> LockUser(CashDb db, Guid id, CancellationToken ct) =>
        db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\"={id} FOR UPDATE")
            .Include(x => x.UserRoles).ThenInclude(x => x.Role).SingleOrDefaultAsync(ct);

    private static async Task EndSessions(CashDb db, User user, CancellationToken ct)
    {
        user.SessionVersion++;
        await db.RefreshTokens.Where(x => x.UserId == user.Id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
        await db.SaveChangesAsync(ct);
    }
}
