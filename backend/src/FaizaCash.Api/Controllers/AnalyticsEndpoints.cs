using FaizaCash.Application.Analytics;
using FaizaCash.Application;
using FaizaCash.Infrastructure.Analytics;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

public static partial class ApiEndpoints
{
    private static void MapAnalytics(WebApplication app)
    {
        app.MapGet("/api/analytics/finance", [Authorize] async (
            HttpContext ctx, CashDb db, ICashboxAccess access, AnalyticsService analytics,
            DateOnly? from, DateOnly? to, long? branchId, long? cashboxId) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var branches = await db.Cashboxes.AsNoTracking().Where(x => allowed.Contains(x.Id))
                .Select(x => x.BranchId).Distinct().ToArrayAsync(ctx.RequestAborted);
            if (branchId.HasValue && !branches.Contains(branchId.Value)) return Results.Forbid();
            if (cashboxId.HasValue && !allowed.Contains(cashboxId.Value)) return Results.Forbid();
            var roles = ctx.User.Claims.Where(x => x.Type == System.Security.Claims.ClaimTypes.Role)
                .Select(x => x.Value).ToArray();
            var scope = new AnalyticsScope(ctx.UserId(), allowed, branches,
                roles.Any(x => x is Admin or Accountant or Manager or Auditor),
                ctx.User.IsInRole(Admin), roles);
            return Results.Ok(await analytics.FinanceAsync(scope, period.From, period.To, branchId, cashboxId, ctx.RequestAborted));
        });

        app.MapGet("/api/analytics/distribution", [Authorize] async (
            HttpContext ctx, CashDb db, ICashboxAccess access, AnalyticsService analytics,
            DateOnly? from, DateOnly? to) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var branches = await db.Cashboxes.AsNoTracking().Where(x => allowed.Contains(x.Id))
                .Select(x => x.BranchId).Distinct().ToArrayAsync(ctx.RequestAborted);
            var roles = ctx.User.Claims.Where(x => x.Type == System.Security.Claims.ClaimTypes.Role).Select(x => x.Value).ToArray();
            var scope = new AnalyticsScope(ctx.UserId(), allowed, branches, roles.Any(x => x is Admin or Accountant or Manager or Auditor), ctx.User.IsInRole(Admin), roles);
            return Results.Ok(await analytics.DistributionAsync(scope, period.From, period.To, ctx.RequestAborted));
        });

        app.MapGet("/api/assistant/status", [Authorize] (AssistantService assistant, CancellationToken ct) => assistant.StatusAsync(ct));
        app.MapPost("/api/assistant/ask", [Authorize] async (AssistantQuestion input, HttpContext ctx, CashDb db, ICashboxAccess access, AssistantService assistant, DateOnly? from, DateOnly? to) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var branches = await db.Cashboxes.AsNoTracking().Where(x => allowed.Contains(x.Id)).Select(x => x.BranchId).Distinct().ToArrayAsync(ctx.RequestAborted);
            var roles = ctx.User.Claims.Where(x => x.Type == System.Security.Claims.ClaimTypes.Role).Select(x => x.Value).ToArray();
            var scope = new AnalyticsScope(ctx.UserId(), allowed, branches, roles.Any(x => x is Admin or Accountant or Manager or Auditor), ctx.User.IsInRole(Admin), roles);
            return Results.Ok(await assistant.AskAsync(scope, input.Question ?? string.Empty, period.From, period.To, ctx.RequestAborted));
        });
    }

    private sealed record AssistantQuestion(string? Question);
}
