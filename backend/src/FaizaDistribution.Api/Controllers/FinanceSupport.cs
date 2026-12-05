using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

/// <summary>Общие правила доступа V10 (агент 02): филиал счёта определяет, кто его видит.</summary>
public static partial class ApiEndpoints
{
    const string FinanceReaders = Admin + "," + Accountant + "," + Manager + "," + Auditor;
    const string FinanceWriters = Admin + "," + Accountant;
    const int MaxFinanceExportRows = 10000;

    static void MapFinance(WebApplication app)
    {
        MapBanking(app);
        MapStatements(app);
        MapTransits(app);
        MapTreasury(app);
        MapScenarios(app);
        MapDebtReports(app);
        MapApprovalLimits(app);
        MapBankAllocations(app);
        MapPaymentRequests(app);
        MapIntegration(app);
    }

    /// <summary>Счета, видимые сотруднику: администратор — все, остальные — счета филиалов своих касс.</summary>
    static async Task<IQueryable<BankAccount>> VisibleAccounts(HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        var branches = await BranchScope.Allowed(ctx, db, access);
        var query = db.BankAccounts.AsNoTracking();
        return branches is null ? query : query.Where(a => branches.Contains(a.BranchId));
    }

    static async Task<BankAccount> RequireAccount(long id, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        await (await VisibleAccounts(ctx, db, access)).SingleOrDefaultAsync(a => a.Id == id, ctx.RequestAborted)
        ?? throw new BusinessException("Банковский счёт не найден или нет доступа к его филиалу.", 404);

    static async Task RequireBranch(long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        var branches = await BranchScope.Allowed(ctx, db, access);
        if (branches is not null && (branchId is null || !branches.Contains(branchId.Value))) throw new BusinessException("Нет доступа к филиалу.", 403);
    }

    static void ExportLimit(int count)
    {
        if (count > MaxFinanceExportRows) throw new BusinessException($"Экспорт ограничен {MaxFinanceExportRows} строками. Уточните период или фильтр.", 413);
    }

    static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);
}
