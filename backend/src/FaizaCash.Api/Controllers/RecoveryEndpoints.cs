using FaizaCash.Infrastructure;

using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

public static class RecoveryEndpoints
{
    public sealed record RequestLink(string? Email);
    public sealed record ResetPassword(string? Token, string? NewPassword);

    public static void MapRecovery(this WebApplication app)
    {
        app.MapPost("/api/auth/forgot-password", (RequestLink request, RecoveryMail mail) =>
        {
            if (!mail.Configured)
                return Results.Problem("Восстановление по почте пока не настроено. Обратитесь к администратору.", statusCode: 503);
            var email = request.Email?.Trim().ToLowerInvariant();
            if (!RecoveryMail.IsMailbox(email))
                return Results.Problem("Введите рабочий адрес электронной почты.", statusCode: 400);
            return mail.Enqueue(email!) ? Results.NoContent() : Results.StatusCode(429);
        }).RequireRateLimiting("login");

        app.MapPost("/api/auth/reset-password", async (ResetPassword request, RecoveryLinks links,
            CashDb db, Audit audit, CancellationToken ct) =>
        {
            if (!Password.Valid(request.NewPassword) || request.NewPassword!.Length > 256)
                return Results.Problem("Пароль должен содержать от 10 до 256 символов, буквы и цифры.", statusCode: 400);
            var invalid = Results.Problem("Срок действия ссылки истёк или она уже использована. Запросите новую ссылку.", statusCode: 400);
            var link = links.Read(request.Token);
            if (link is null) return invalid;
            var (id, stamp) = link.Value;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\"={id} FOR UPDATE")
                .SingleOrDefaultAsync(ct);
            if (user is null || !user.Active || Tokens.Hash(user.PasswordHash) != stamp) return invalid;
            user.PasswordHash = Password.Hash(request.NewPassword);
            user.MustChangePassword = false;
            user.SessionVersion++;
            await db.RefreshTokens.Where(x => x.UserId == id && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            await audit.Add(id, "password_recovered", "user", null, new { });
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequireRateLimiting("login");
    }
}
