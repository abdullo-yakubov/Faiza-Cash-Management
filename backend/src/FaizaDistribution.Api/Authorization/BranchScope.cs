using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

/// <summary>Филиалы сотрудника определяются назначенными ему кассами. null — администратор, без ограничений.</summary>
public static class BranchScope
{
    public static async Task<long[]?> Allowed(HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (ctx.User.IsInRole("admin")) return null;
        var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        return await db.Cashboxes.Where(x => boxes.Contains(x.Id)).Select(x => x.BranchId).Distinct().ToArrayAsync(ctx.RequestAborted);
    }

    /// <summary>Задолженность без филиала относится ко всей организации.</summary>
    public static IQueryable<Settlement> Visible(this IQueryable<Settlement> query, long[]? branches) =>
        branches is null ? query : query.Where(x => x.BranchId == null || branches.Contains(x.BranchId.Value));

    public static IQueryable<Settlement> Outstanding(this IQueryable<Settlement> query) =>
        query.Where(x => x.Status == "open" || x.Status == "partially_paid");
}
