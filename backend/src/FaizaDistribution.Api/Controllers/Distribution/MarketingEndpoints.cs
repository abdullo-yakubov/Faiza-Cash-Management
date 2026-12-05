using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services.Distribution;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Маркетинг V10 (Agent 02): кампании, расходы со ссылкой на финансовый документ, план-факт и эффективность.
public static partial class DistributionApi
{
    private static void MapMarketing(RouteGroupBuilder api)
    {
        var write = Writers.Split(',');

        api.MapGet("/campaigns", async (string? status, HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            var rows = await db.MarketingCampaigns.AsNoTracking()
                .Where(c => (branches == null || c.BranchId == null || branches.Contains(c.BranchId.Value)) && (status == null || c.Status == status))
                .OrderByDescending(c => c.StartDate).ThenByDescending(c => c.Id).Take(500)
                .Select(c => new { campaign = c, spent = c.Expenses.Sum(e => e.Amount) }).ToListAsync(ctx.RequestAborted);
            return Results.Ok(rows.Select(r => new { campaign = MarketingService.View(r.campaign), r.spent, remaining = r.campaign.Budget - r.spent }));
        }).RequireAuthorization(p => p.RequireRole(MarketingReaders.Split(',')));
        api.MapPost("/campaigns", async (MarketingCampaignInput input, HttpContext ctx, CashDb db, MarketingService marketing) =>
        {
            var (campaign, created) = await marketing.Create(input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/campaigns/{campaign.Id}", MarketingService.View(campaign)) : Results.Ok(MarketingService.View(campaign));
        }).RequireAuthorization(p => p.RequireRole(MarketingWriters.Split(',')));
        api.MapPost("/campaigns/{id:long}/status", async (long id, CampaignStatusInput input, HttpContext ctx, CashDb db, MarketingService marketing) =>
            Results.Ok(MarketingService.View(await marketing.ChangeStatus(id, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole(MarketingWriters.Split(',')));
        api.MapGet("/campaigns/{id:long}/expenses", async (long id, HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            if (!await db.MarketingCampaigns.AnyAsync(c => c.Id == id && (branches == null || c.BranchId == null || branches.Contains(c.BranchId.Value)), ctx.RequestAborted)) return Results.NotFound();
            return Results.Ok((await db.MarketingExpenses.AsNoTracking().Where(e => e.CampaignId == id).OrderBy(e => e.Date).ThenBy(e => e.Id).ToListAsync(ctx.RequestAborted)).Select(MarketingService.View));
        }).RequireAuthorization(p => p.RequireRole(MarketingReaders.Split(',')));
        api.MapPost("/campaigns/{id:long}/expenses", async (long id, MarketingExpenseInput input, HttpContext ctx, CashDb db, MarketingService marketing) =>
        {
            var (expense, created) = await marketing.AddExpense(id, input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/campaigns/{id}/expenses", MarketingService.View(expense)) : Results.Ok(MarketingService.View(expense));
        }).RequireAuthorization(p => p.RequireRole([.. write, "accountant"]));
        api.MapGet("/campaigns/{id:long}/effect", async (long id, HttpContext ctx, CashDb db, MarketingService marketing) =>
            Results.Ok(await marketing.Effect(id, await Branches(ctx, db), ctx.RequestAborted)))
            .RequireAuthorization(p => p.RequireRole(MarketingReaders.Split(',')));
    }
}
