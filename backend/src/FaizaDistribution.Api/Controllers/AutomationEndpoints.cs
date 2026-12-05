using FaizaDistribution.Application.Automation;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Automation;
using Microsoft.AspNetCore.Authorization;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    /// <summary>Background job status and manual start (administrator only). Jobs read data and never post documents.</summary>
    private static void MapAutomation(WebApplication app)
    {
        app.MapGet("/api/automation/jobs", [Authorize(Roles = Admin)] (AutomationRunner runner, AutomationState state) =>
            Results.Ok(runner.Jobs.Select(state.Status)))
            .RequireRateLimiting(RateLimitPolicies.Analytics);

        app.MapPost("/api/automation/jobs/{name}/run", [Authorize(Roles = Admin)] async (string name, AutomationRunner runner, HttpContext ctx, Audit audit) =>
        {
            if (runner.Jobs.All(j => j.Name != name)) return Results.NotFound();
            if (!runner.Trigger(name)) return Results.Conflict(new { detail = "Задача уже выполняется или отключена." });
            await audit.Add(ctx.UserId(), "automation_job_started", "automation", null, new { job = name });
            return Results.Accepted("/api/automation/jobs", new { job = name, state = "started" });
        }).RequireRateLimiting(RateLimitPolicies.Jobs);
    }

    /// <summary>Alerts of background jobs that the current user may see (same rules as debts and warehouse reading).</summary>
    internal static async Task<IReadOnlyList<AutomationAlert>> AutomationAlertsFor(HttpContext ctx, CashDb db, Application.ICashboxAccess access, AutomationState state)
    {
        var branches = await BranchScope.Allowed(ctx, db, access);
        var viewer = new AlertViewer(ctx.User.IsInRole(Admin),
            ctx.User.IsInRole(Admin) || ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager) || ctx.User.IsInRole(Auditor),
            ctx.User.IsInRole(Admin) || ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager) || ctx.User.IsInRole(Auditor),
            branches ?? []);
        return state.AlertsFor(viewer);
    }
}
