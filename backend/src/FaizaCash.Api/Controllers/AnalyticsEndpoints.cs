using FaizaDistribution.Application.Analytics;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure.Analytics;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    private static void MapAnalytics(WebApplication app)
    {
        app.MapGet("/api/analytics/finance", [Authorize] async (
            HttpContext ctx, CashDb db, ICashboxAccess access, AnalyticsService analytics,
            DateOnly? from, DateOnly? to, long? branchId, long? cashboxId) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var scope = await AnalyticsScopeFor(ctx, db, access);
            if (branchId.HasValue && !(scope.Branches ?? []).Contains(branchId.Value)) return Results.Forbid();
            if (cashboxId.HasValue && !scope.Cashboxes.Contains(cashboxId.Value)) return Results.Forbid();
            return Results.Ok(await analytics.FinanceAsync(scope, period.From, period.To, branchId, cashboxId, ctx.RequestAborted));
        }).RequireRateLimiting(RateLimitPolicies.Analytics);

        app.MapGet("/api/analytics/distribution", [Authorize] async (
            HttpContext ctx, CashDb db, ICashboxAccess access, AnalyticsService analytics, DateOnly? from, DateOnly? to) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var scope = await AnalyticsScopeFor(ctx, db, access);
            return Results.Ok(await analytics.DistributionAsync(scope, period.From, period.To, ctx.RequestAborted));
        }).RequireRateLimiting(RateLimitPolicies.Analytics);

        // Corporate KPIs with formula and source for each value; displayed by the frontend dashboard.
        app.MapGet("/api/bi/kpis", [Authorize] async (
            HttpContext ctx, CashDb db, ICashboxAccess access, BiService bi, DateOnly? from, DateOnly? to, long? branchId) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var scope = await AnalyticsScopeFor(ctx, db, access);
            if (branchId.HasValue && !(scope.Branches ?? []).Contains(branchId.Value)) return Results.Forbid();
            return Results.Ok(await bi.KpisAsync(scope, period.From, period.To, branchId, ctx.RequestAborted));
        }).RequireRateLimiting(RateLimitPolicies.Analytics);

        app.MapGet("/api/assistant/status", [Authorize] (AssistantService assistant, CancellationToken ct) => assistant.StatusAsync(ct))
            .RequireRateLimiting(RateLimitPolicies.Analytics);
        app.MapPost("/api/assistant/ask", [Authorize] async (AssistantQuestion input, HttpContext ctx, CashDb db, ICashboxAccess access, AssistantService assistant, DateOnly? from, DateOnly? to) =>
        {
            var period = AnalyticsService.Period(Local.Today, from, to);
            var scope = await AnalyticsScopeFor(ctx, db, access);
            return Results.Ok(await assistant.AskAsync(scope, input.Question ?? string.Empty, period.From, period.To, ctx.RequestAborted));
        }).RequireRateLimiting(RateLimitPolicies.Assistant);
    }

    /// <summary>
    /// The analytics scope is computed on the server from the user's assigned cashboxes and roles, never from the request.
    /// Branches are those of the assigned cashboxes; debts are visible to admin, accountant, manager and auditor.
    /// </summary>
    internal static async Task<AnalyticsScope> AnalyticsScopeFor(HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        var branches = await db.Cashboxes.AsNoTracking().Where(x => allowed.Contains(x.Id))
            .Select(x => x.BranchId).Distinct().ToArrayAsync(ctx.RequestAborted);
        var roles = ctx.User.Claims.Where(x => x.Type == System.Security.Claims.ClaimTypes.Role).Select(x => x.Value).ToArray();
        return new AnalyticsScope(ctx.UserId(), allowed, branches,
            roles.Any(x => x is Admin or Accountant or Manager or Auditor), ctx.User.IsInRole(Admin), roles);
    }

    private sealed record AssistantQuestion(string? Question);
}
