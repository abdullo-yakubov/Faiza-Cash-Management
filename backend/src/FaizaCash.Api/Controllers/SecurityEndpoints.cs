using Microsoft.Extensions.Options;
using FaizaDistribution.Infrastructure.Settings;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Центр безопасности, контроль целостности журнала, глобальный поиск с учётом прав и состояние системы.
public static partial class ApiEndpoints
{
    static void MapSecurity(WebApplication app, IConfiguration configuration)
    {
        app.MapGet("/api/settings/security", [Authorize(Roles = Admin + "," + Auditor)] async (CashDb db, IOptions<SecuritySettings> security, CancellationToken ct) =>
        {
            var org = await db.Organizations.AsNoTracking().SingleAsync(ct);
            return Results.Ok(new { org.IdleLockMinutes, org.SessionAbsoluteHours, org.ApprovalThreshold, requireTwoFactor = security.Value.RequireTwoFactor,
                separateAdminDuties = security.Value.SeparateAdminDuties });
        });
        app.MapPut("/api/settings/security", [Authorize(Roles = Admin)] async (SecuritySettingsInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            if (x.IdleLockMinutes is < 1 or > 60 || x.SessionAbsoluteHours is < 1 or > 24 || x.ApprovalThreshold is not null && (!Money.IsValid(x.ApprovalThreshold.Value)))
                return Results.Problem("Интервал блокировки 1–60 минут, срок сеанса 1–24 часа, порог согласования — положительная сумма.", statusCode: 400);
            var org = await db.Organizations.SingleAsync(ctx.RequestAborted);
            var before = new { org.IdleLockMinutes, org.SessionAbsoluteHours, org.ApprovalThreshold };
            if (x.IdleLockMinutes.HasValue) org.IdleLockMinutes = x.IdleLockMinutes.Value;
            if (x.SessionAbsoluteHours.HasValue) org.SessionAbsoluteHours = x.SessionAbsoluteHours.Value;
            if (x.ApprovalThreshold.HasValue || x.ClearApprovalThreshold) org.ApprovalThreshold = x.ClearApprovalThreshold ? null : x.ApprovalThreshold;
            await audit.Add(ctx.UserId(), "security_settings_updated", "organization", org.Id, new { before, after = new { org.IdleLockMinutes, org.SessionAbsoluteHours, org.ApprovalThreshold } });
            return Results.NoContent();
        });

        app.MapGet("/api/security/overview", [Authorize(Roles = Admin + "," + Auditor)] async (CashDb db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var since = now.AddMinutes(-15);
            var day = now.AddDays(-1);
            var org = await db.Organizations.AsNoTracking().SingleAsync(ct);
            var activeSessions = await db.Sessions.AsNoTracking().Where(x => x.RevokedAt == null && x.AbsoluteExpiresAt > now).ToListAsync(ct);
            var withoutTwoFactor = await db.Users.AsNoTracking().Where(x => x.Active && !x.TotpEnabled).OrderBy(x => x.FullName).Select(x => new { x.Id, x.FullName, x.EmployeeCode }).ToListAsync(ct);
            var lockedLogins = await db.LoginAttempts.AsNoTracking().Where(x => !x.Succeeded && x.CreatedAt > since).GroupBy(x => x.Login).Where(g => g.Count() >= AddressFailureLimit).Select(g => g.Key).CountAsync(ct);
            var securityActions = new[] { "login_failed", "login_blocked", "two_factor_failed", "two_factor_reset", "two_factor_disabled", "refresh_token_reuse", "access_denied", "session_unlock_failed", "approval_self_denied", "user_password_reset_link", "login_new_device", "user_sessions_revoked" };
            var recent = await db.AuditEvents.AsNoTracking().Where(x => securityActions.Contains(x.Action) && x.CreatedAt > day).OrderByDescending(x => x.Id).Take(50)
                .Select(x => new { x.Id, x.Action, x.UserId, x.Result, x.IpAddress, timestampUtc = x.CreatedAt }).ToListAsync(ct);
            return Results.Ok(new
            {
                activeSessions = activeSessions.Count, lockedSessions = activeSessions.Count(x => Sessions.IsLocked(x, org.IdleLockMinutes, now)), lockedLogins,
                usersWithoutTwoFactor = withoutTwoFactor, failedLoginsLast24h = await db.AuditEvents.CountAsync(x => x.Action == "login_failed" && x.CreatedAt > day, ct),
                deniedLast24h = await db.AuditEvents.CountAsync(x => x.Result == "denied" && x.CreatedAt > day, ct),
                recent = recent.Select(x => new { x.Id, x.Action, x.UserId, x.Result, x.IpAddress, timestampUtc = Sessions.Utc(x.timestampUtc) })
            });
        });

        app.MapGet("/api/audit/integrity", [Authorize(Roles = Admin + "," + Auditor)] async (CashDb db, HttpContext ctx, Audit audit) =>
        {
            while (await AuditChain.SealPending(db, ct: ctx.RequestAborted) > 0) { }
            var report = await AuditChain.Verify(db, ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "audit_integrity_checked", "audit", null, new { report.Valid, report.CheckedLinks, report.LastSeq }, new AuditScope(Result: report.Valid ? "success" : "failed"));
            return Results.Ok(report);
        });

        // Выгрузка журнала уполномоченным ролям. Ячейки экранируются от формул, не более 10 000 строк.
        app.MapGet("/api/audit/export.csv", [Authorize(Roles = Admin + "," + Auditor)] async (CashDb db, HttpContext ctx, Audit audit, string? from, string? to, string? action, Guid? userId, long? cashboxId) =>
        {
            DateTime? start = DateTimeOffset.TryParse(from, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var a) ? a.UtcDateTime : null;
            DateTime? end = DateTimeOffset.TryParse(to, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var b) ? b.UtcDateTime : null;
            var query = db.AuditEvents.AsNoTracking().Where(x => (!start.HasValue || x.CreatedAt >= start) && (!end.HasValue || x.CreatedAt <= end) && (action == null || x.Action == action) && (!userId.HasValue || x.UserId == userId) && (!cashboxId.HasValue || x.CashboxId == cashboxId));
            if (await query.CountAsync(ctx.RequestAborted) > 10000) return Results.Problem("Слишком много строк. Сузьте период.", statusCode: 413);
            var rows = await query.OrderBy(x => x.Id).ToListAsync(ctx.RequestAborted);
            var lines = new List<string> { "EventId;TimestampUtc;UserId;UserRole;Action;EntityType;EntityId;BranchId;CashRegisterId;ShiftId;Result;Reason;SessionId;CorrelationId;Details" };
            lines.AddRange(rows.Select(e => string.Join(';', new object?[] { e.Id, Sessions.Utc(e.CreatedAt).ToString("O"), e.UserId, e.UserRole, e.Action, e.Entity, e.EntityId, e.BranchId, e.CashboxId, e.ShiftId, e.Result, e.Reason, e.SessionId, e.CorrelationId, e.Details }
                .Select(v => ReportEndpoints.Cell(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "")))));
            await audit.Add(ctx.UserId(), "audit_exported", "audit", null, new { rows = rows.Count, from, to, action });
            return Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", lines))).ToArray(), "text/csv; charset=utf-8", "faiza-audit.csv");
        });

        // Глобальный поиск: каждая группа результатов фильтруется теми же правами, что и её раздел.
        app.MapGet("/api/search", [Authorize] async (string? q, HttpContext ctx, CashDb db, ICashboxAccess access, int limit = 10) =>
        {
            var text = q?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length < 2 || text.Length > 100 || text.Contains('\0')) return Results.Problem("Введите от 2 до 100 символов.", statusCode: 400);
            limit = Math.Clamp(limit, 1, 25);
            var ct = ctx.RequestAborted;
            var boxes = await access.AllowedCashboxes(ctx.UserId(), ct);
            var lower = text.ToLowerInvariant();
            var operations = await db.Operations.AsNoTracking().Where(x => boxes.Contains(x.CashboxId) && ((x.DocumentNumber ?? "").ToLower().Contains(lower) || x.Description.ToLower().Contains(lower)))
                .OrderByDescending(x => x.Id).Take(limit).Select(x => new { x.Id, x.DocumentNumber, x.Description, x.Status, x.Type, x.Amount, x.Date, x.CashboxId }).ToListAsync(ct);
            var transfers = await db.Transfers.AsNoTracking().Where(x => boxes.Contains(x.SourceCashboxId) && boxes.Contains(x.TargetCashboxId) && ((x.Number ?? "").ToLower().Contains(lower) || x.Description.ToLower().Contains(lower)))
                .OrderByDescending(x => x.Id).Take(limit).Select(x => new { x.Id, x.Number, x.Description, x.Amount, x.Date }).ToListAsync(ct);
            var shifts = await db.Shifts.AsNoTracking().Where(x => boxes.Contains(x.CashboxId) && (x.Number ?? "").ToLower().Contains(lower))
                .OrderByDescending(x => x.Id).Take(limit).Select(x => new { x.Id, x.Number, x.CashboxId, x.Date, x.Status }).ToListAsync(ct);
            var cashboxes = await db.Cashboxes.AsNoTracking().Where(x => boxes.Contains(x.Id) && (x.Code.ToLower().Contains(lower) || x.Name.ToLower().Contains(lower)))
                .Take(limit).Select(x => new { x.Id, x.Code, x.Name, x.Active }).ToListAsync(ct);
            var counterparties = await db.Counterparties.AsNoTracking().Where(x => x.Name.ToLower().Contains(lower) || (x.TaxCode ?? "").Contains(text))
                .Take(limit).Select(x => new { x.Id, x.Name, x.Kind }).ToListAsync(ct);
            var users = ctx.User.IsInRole(Admin)
                ? await db.Users.AsNoTracking().Where(x => x.FullName.ToLower().Contains(lower) || x.Login.Contains(lower) || (x.EmployeeCode ?? "").ToLower().Contains(lower))
                    .Take(limit).Select(x => new { x.Id, x.FullName, x.EmployeeCode, x.Active }).ToListAsync(ct)
                : [];
            return Results.Ok(new { query = text, operations, transfers, shifts, cashboxes, counterparties, users });
        }).RequireRateLimiting(RateLimitPolicies.Search);

        // Liveness — процесс жив; readiness — база доступна и миграции применены.
        app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/health/ready", async (CashDb db, CancellationToken ct) =>
        {
            if (!await db.Database.CanConnectAsync(ct)) return Results.Problem("База данных недоступна.", statusCode: 503);
            return (await db.Database.GetPendingMigrationsAsync(ct)).Any() ? Results.Problem("Есть неприменённые миграции.", statusCode: 503) : Results.Ok(new { status = "ready" });
        });
        app.MapGet("/api/system/health", [Authorize(Roles = Admin)] async (CashDb db, RecoveryMail mail, BackupService backups, CancellationToken ct) =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var database = await db.Database.CanConnectAsync(ct);
            var latency = watch.ElapsedMilliseconds;
            var pending = database ? (await db.Database.GetPendingMigrationsAsync(ct)).Count() : -1;
            var unsealed = database ? await db.AuditEvents.LongCountAsync(e => !db.AuditSeals.Any(s => s.EventId == e.Id), ct) : -1;
            var openShifts = database ? await db.Shifts.CountAsync(x => x.Status == "open" && x.Date < Local.Today, ct) : -1;
            return Results.Ok(new
            {
                database = new { ok = database, latencyMs = latency, pendingMigrations = pending },
                mail = new { configured = mail.Configured, lastSentAt = mail.LastSentAt, lastFailureAt = mail.LastFailureAt },
                backups = await backups.StatusAsync(ct),
                audit = new { unsealedEvents = unsealed },
                unclosedShiftsFromPreviousDays = openShifts,
                serverTimeUtc = DateTimeOffset.UtcNow
            });
        });
    }
}
