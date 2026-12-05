using FaizaDistribution.Infrastructure;

using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

public static class RecoveryEndpoints
{
    public sealed record RequestLink(string? Email);
    public sealed record ResetPassword(string? Token, string? NewPassword);
    public sealed record CheckLink(string? Token);

    private static IResult Invalid() => Results.Problem("Ссылка недействительна или уже использована. Запросите новую ссылку.", statusCode: 400,
        extensions: new Dictionary<string, object?> { ["code"] = "token_invalid" });
    private static IResult Expired() => Results.Problem("Срок действия ссылки истёк. Запросите новую ссылку.", statusCode: 400,
        extensions: new Dictionary<string, object?> { ["code"] = "token_expired" });

    public static void MapRecovery(this WebApplication app)
    {
        // Ответ одинаков для существующего и несуществующего адреса: поиск выполняется в фоновой очереди.
        app.MapPost("/api/auth/forgot-password", (RequestLink request, RecoveryMail mail) =>
        {
            if (!mail.Configured)
                return Results.Problem("Восстановление по почте пока не настроено. Обратитесь к администратору.", statusCode: 503,
                    extensions: new Dictionary<string, object?> { ["code"] = "mail_not_configured" });
            var email = request.Email?.Trim().ToLowerInvariant();
            if (!RecoveryMail.IsMailbox(email))
                return Results.Problem("Введите рабочий адрес электронной почты.", statusCode: 400);
            return mail.Enqueue(email!) ? Results.NoContent() : Results.StatusCode(429);
        }).RequireRateLimiting(RateLimitPolicies.Login);

        // Проверка ссылки до ввода нового пароля: форма сразу показывает «истекла» или «недействительна».
        app.MapPost("/api/auth/reset-password/check", async (CheckLink request, RecoveryLinks links, CashDb db, CancellationToken ct) =>
        {
            var link = links.Inspect(request.Token);
            if (link.State == RecoveryLinkState.Invalid) return Invalid();
            if (link.State == RecoveryLinkState.Expired) return Expired();
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == link.UserId, ct);
            return user is null || !user.Active || Tokens.Hash(user.PasswordHash) != link.PasswordStamp ? Invalid() : Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicies.Login);

        app.MapPost("/api/auth/reset-password", async (ResetPassword request, RecoveryLinks links, RecoveryMail mail,
            CashDb db, Audit audit, CancellationToken ct) =>
        {
            if (!Password.Valid(request.NewPassword) || request.NewPassword!.Length > 256)
                return Results.Problem("Пароль должен содержать от 10 до 256 символов, буквы и цифры.", statusCode: 400);
            var link = links.Inspect(request.Token);
            if (link.State == RecoveryLinkState.Invalid) return Invalid();
            if (link.State == RecoveryLinkState.Expired) return Expired();
            var id = link.UserId;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\"={id} FOR UPDATE")
                .SingleOrDefaultAsync(ct);
            // Отпечаток хеша пароля в токене делает ссылку одноразовой: после смены пароля он не совпадает.
            if (user is null || !user.Active || Tokens.Hash(user.PasswordHash) != link.PasswordStamp) return Invalid();
            user.PasswordHash = Password.Hash(request.NewPassword);
            user.MustChangePassword = false;
            await Sessions.RevokeAll(db, user, "password_recovered", ct);
            // Второй фактор не снимается: после восстановления вход по-прежнему требует код приложения.
            await audit.Add(id, "password_recovered", "user", null, new { twoFactorEnabled = user.TotpEnabled });
            await tx.CommitAsync(ct);
            mail.Enqueue(new MailJob("password_changed", UserId: id));
            return Results.NoContent();
        }).RequireRateLimiting(RateLimitPolicies.Login);
    }
}
