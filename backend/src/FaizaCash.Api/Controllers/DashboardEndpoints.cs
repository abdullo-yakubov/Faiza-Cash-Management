using FaizaDistribution.Domain;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
static void MapDashboard(WebApplication app, IConfiguration configuration)
{
app.MapGet("/api/summary", [Authorize] async (HttpContext ctx,ICashboxAccess access,IBalanceService balanceService,long cashboxId, DateOnly? from, DateOnly? to) =>
{
    await access.Require(ctx.UserId(),cashboxId,ctx.RequestAborted);
    var end = to ?? Local.Today; var start = from ?? (end.DayNumber>=30?end.AddDays(-30):DateOnly.MinValue);
    if(start==DateOnly.MinValue||start>end||end.DayNumber-start.DayNumber>3660)throw new BusinessException("Укажите корректный период отчёта.",400);
    var total=await balanceService.PeriodAsync([cashboxId],start,end,ctx.RequestAborted);
    return Results.Ok(new{from=start,to=end,opening=total.Opening,activationAmount=total.Activation,income=total.Income,expense=total.Expense,closing=total.Closing});
});

app.MapGet("/api/notifications", [Authorize] async (HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balanceService, BackupService backups, FaizaDistribution.Infrastructure.Automation.AutomationState automation) =>
{
    var allowed=await access.AllowedCashboxes(ctx.UserId(),ctx.RequestAborted);
    var today=Local.Today;
    var items=new List<object>();
    var canViewDebts=ctx.User.IsInRole(Admin)||ctx.User.IsInRole(Accountant)||ctx.User.IsInRole(Manager)||ctx.User.IsInRole(Auditor);
    if(canViewDebts)
    {
        var overdue=await db.Settlements.AsNoTracking().Visible(await BranchScope.Allowed(ctx,db,access)).Outstanding().CountAsync(x=>x.DueDate<today,ctx.RequestAborted);
        if(overdue>0) items.Add(new{code="overdue_debt",severity="warning",message=$"Просроченных задолженностей: {overdue}."});
    }
    var boxes=await db.Cashboxes.AsNoTracking().Where(x=>allowed.Contains(x.Id)&&x.Active&&x.BalanceLimit!=null).ToListAsync(ctx.RequestAborted);
    var current=await balanceService.AtAsync(boxes.Select(x=>x.Id).ToArray(),today,ctx.RequestAborted);
    foreach(var box in boxes)
    {
        if(current[box.Id]>box.BalanceLimit) items.Add(new{code="cash_limit",severity="warning",message=$"Касса {box.Code} превысила лимит остатка."});
    }
    var gaps=await db.Shifts.AsNoTracking().CountAsync(x=>allowed.Contains(x.CashboxId)&&x.Status=="closed"&&x.ClosingDifference!=null&&x.ClosingDifference!=0&&x.ClosedAt>=DateTime.UtcNow.AddDays(-14),ctx.RequestAborted);
    if(gaps>0) items.Add(new{code="shift_discrepancy",severity="warning",message=$"Смен с расхождением за 14 дней: {gaps}."});
    if(ctx.User.IsInRole(Admin))
    {
        var status=await backups.StatusAsync(ctx.RequestAborted);
        if(status.Status=="failed") items.Add(new{code="backup_failed",severity="danger",message="Последняя попытка резервного копирования завершилась ошибкой."});
    }
    // Background job alerts (read-only monitoring); the backup failure is already reported above.
    foreach(var alert in (await AutomationAlertsFor(ctx,db,access,automation)).Where(x=>x.Code!="backup_failed"))
    {
        items.Add(new{code=alert.Code,severity=alert.Severity,message=alert.Message,source="automation"});
    }
    return Results.Ok(items);
});
app.MapGet("/api/dashboard", [Authorize] async (BackupService backups,HttpContext ctx,CashDb db,ICashboxAccess access,IBalanceService balanceService,DateOnly? from,DateOnly? to,long? branchId,long? cashboxId,long? categoryId,long? counterpartyId) =>
{
    var allowed=await access.AllowedCashboxes(ctx.UserId(),ctx.RequestAborted); var end=to??Local.Today; var start=from??end.AddDays(-30);
    if(start>end||end.DayNumber-start.DayNumber>3660)return Results.BadRequest();
    var canViewDebts=ctx.User.IsInRole(Admin)||ctx.User.IsInRole(Accountant)||ctx.User.IsInRole(Manager)||ctx.User.IsInRole(Auditor);
    var boxes=await db.Cashboxes.AsNoTracking().Include(x=>x.Branch).Where(x=>allowed.Contains(x.Id)&&(!branchId.HasValue||x.BranchId==branchId)&&(!cashboxId.HasValue||x.Id==cashboxId)).ToListAsync(ctx.RequestAborted);
    var boxIds=boxes.Select(x=>x.Id).ToArray();
    var ending=await balanceService.AtAsync(boxIds,end,ctx.RequestAborted);
    var balances=boxes.Select(b=>new{b.Id,b.Code,b.Name,branchId=b.BranchId,branch=b.Branch.Name,currency=b.CurrencyId,limit=b.BalanceLimit,balance=ending[b.Id]}).ToArray();
    var external=db.Operations.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)&&x.Status=="posted"&&x.TransferId==null&&x.Date>=start&&x.Date<=end);
    if(categoryId.HasValue) external=external.Where(x=>x.CategoryId==categoryId);
    if(counterpartyId.HasValue) external=external.Where(x=>x.CounterpartyId==counterpartyId);
    var totals=await external.GroupBy(_=>1).Select(g=>new{income=g.Where(x=>x.Type=="income").Sum(x=>x.Amount),expense=g.Where(x=>x.Type=="expense").Sum(x=>x.Amount),count=g.Count()}).SingleOrDefaultAsync(ctx.RequestAborted);
    var income=totals?.income??0m; var expense=totals?.expense??0m;
    var transfers=await db.Transfers.AsNoTracking().Where(x=>boxIds.Contains(x.SourceCashboxId)&&x.Date>=start&&x.Date<=end).SumAsync(x=>(decimal?)x.Amount,ctx.RequestAborted)??0m;
    var today=Local.Today;
    var monthStart=new DateOnly(today.Year,today.Month,1);
    var windowStart=today.AddDays(-6)<monthStart?today.AddDays(-6):monthStart;
    var windowOperations=db.Operations.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)&&x.Status=="posted"&&x.TransferId==null&&x.Date>=windowStart&&x.Date<=today);
    if(categoryId.HasValue)windowOperations=windowOperations.Where(x=>x.CategoryId==categoryId);
    if(counterpartyId.HasValue)windowOperations=windowOperations.Where(x=>x.CounterpartyId==counterpartyId);
    var windowTotals=await windowOperations.GroupBy(_=>1).Select(g=>new
    {
        todayIncome=g.Where(x=>x.Date==today&&x.Type=="income").Sum(x=>x.Amount),
        todayExpense=g.Where(x=>x.Date==today&&x.Type=="expense").Sum(x=>x.Amount),
        weekIncome=g.Where(x=>x.Date>=today.AddDays(-6)&&x.Type=="income").Sum(x=>x.Amount),
        weekExpense=g.Where(x=>x.Date>=today.AddDays(-6)&&x.Type=="expense").Sum(x=>x.Amount),
        monthIncome=g.Where(x=>x.Date>=monthStart&&x.Type=="income").Sum(x=>x.Amount),
        monthExpense=g.Where(x=>x.Date>=monthStart&&x.Type=="expense").Sum(x=>x.Amount)
    }).SingleOrDefaultAsync(ctx.RequestAborted);
    var periodTotals=new
    {
        todayIncome=windowTotals?.todayIncome??0m,todayExpense=windowTotals?.todayExpense??0m,
        weekIncome=windowTotals?.weekIncome??0m,weekExpense=windowTotals?.weekExpense??0m,
        monthIncome=windowTotals?.monthIncome??0m,monthExpense=windowTotals?.monthExpense??0m
    };
    var visibleDebts=db.Settlements.AsNoTracking().Visible(await BranchScope.Allowed(ctx,db,access)).Where(x=>!branchId.HasValue||x.BranchId==null||x.BranchId==branchId);
    var debt=await visibleDebts.Outstanding().Where(x=>canViewDebts).GroupBy(x=>x.Direction).Select(g=>new{direction=g.Key,total=g.Sum(x=>x.TotalAmount-x.PaidAmount)}).ToListAsync(ctx.RequestAborted);
    var overdue=canViewDebts?await visibleDebts.Outstanding().Where(x=>x.DueDate<today).SumAsync(x=>(decimal?)(x.TotalAmount-x.PaidAmount),ctx.RequestAborted)??0m:0m;
    var debtStatuses=await visibleDebts.Where(x=>canViewDebts&&x.Status!="cancelled").GroupBy(x=>x.Status).Select(g=>new{status=g.Key,count=g.Count(),total=g.Sum(x=>x.TotalAmount-x.PaidAmount)}).ToListAsync(ctx.RequestAborted);
    var categories=await external.GroupBy(x=>new{x.Category.Name,x.Type}).Select(g=>new{name=g.Key.Name,type=g.Key.Type,amount=g.Sum(x=>x.Amount)}).OrderByDescending(x=>x.amount).ToListAsync(ctx.RequestAborted);
    var latest=await db.Operations.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)).OrderByDescending(x=>x.CreatedAt).Take(10).Select(x=>new{x.Id,x.CashboxId,x.Date,x.Type,x.Status,x.Amount,x.Description,x.DocumentNumber,transfer=x.TransferId!=null}).ToListAsync(ctx.RequestAborted);
    var openShifts=await db.Shifts.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)&&x.Status=="open").Select(x=>new{x.Id,x.CashboxId,x.Date,x.OpeningBalance,x.Status}).ToListAsync(ctx.RequestAborted);
    var flow=await external.GroupBy(x=>x.Date).Select(g=>new
    {
        date=g.Key,
        income=g.Where(x=>x.Type=="income").Sum(x=>x.Amount),
        expense=g.Where(x=>x.Type=="expense").Sum(x=>x.Amount),
        net=g.Sum(x=>x.Type=="income"?x.Amount:-x.Amount)
    }).OrderBy(x=>x.date).ToListAsync(ctx.RequestAborted);
    var balanceTrend=await balanceService.TrendAsync(boxIds,start,end,ctx.RequestAborted);
    var branches=balances.GroupBy(x=>new{x.branchId,x.branch}).Select(g=>new{id=g.Key.branchId,name=g.Key.branch,balance=g.Sum(x=>x.balance)}).ToList();
    var warnings=new List<object>();
    warnings.AddRange(openShifts.Where(x=>x.OpeningBalance<0).Select(x=>new{code="negative_shift_opening",message=$"Отрицательный начальный остаток смены #{x.Id}."}));
    warnings.AddRange(balances.Where(x=>x.limit.HasValue&&x.balance>x.limit.Value).Select(x=>new{code="cash_limit",cashboxId=x.Id,message=$"{x.branch} · {x.Name}: превышение лимита",amount=x.balance-x.limit!.Value}));
    var gapShifts=await db.Shifts.AsNoTracking().Where(x=>boxIds.Contains(x.CashboxId)&&x.Status=="closed"&&x.ClosingDifference!=null&&x.ClosingDifference!=0&&x.Date>=start&&x.Date<=end).OrderByDescending(x=>x.Date).Take(5).Select(x=>new{x.Id,x.Date,x.ClosingDifference}).ToListAsync(ctx.RequestAborted);
    warnings.AddRange(gapShifts.Select(x=>new{code="shift_discrepancy",message=$"Расхождение при закрытии смены №{x.Id} от {x.Date:dd.MM.yyyy}",amount=x.ClosingDifference}));
    warnings.AddRange(openShifts.Where(x=>x.Date<today).Select(x=>new{code="stale_shift",message=$"Смена №{x.Id} от {x.Date:dd.MM.yyyy} не закрыта"}));
    if(overdue>0) warnings.Add(new{code="overdue_debt",message="Просроченная задолженность",amount=overdue});
    if(ctx.User.IsInRole(Admin)&&(await backups.StatusAsync(ctx.RequestAborted)).Status=="failed")
        warnings.Add(new{code="backup_failed",message="Последняя попытка резервного копирования завершилась ошибкой."});
    return Results.Ok(new{period=new{from=start,to=end},periodTotals,totalBalance=balances.Sum(x=>x.balance),income,expense,net=income-expense,operationCount=totals?.count??0,activeCashboxes=boxes.Count(x=>x.Active),transfers,overdue,canViewDebts,balances,branches,categories,debts=debt,debtStatuses,cashflow=flow,balanceTrend,latestOperations=latest,openShifts,warnings});
});

app.MapGet("/api/category-summary",[Authorize] async(HttpContext ctx,CashDb db,ICashboxAccess access,long cashboxId,DateOnly from,DateOnly to)=>{await access.Require(ctx.UserId(),cashboxId,ctx.RequestAborted);return Results.Ok(await db.Operations.Where(x=>x.CashboxId==cashboxId&&x.Status=="posted"&&x.Date>=from&&x.Date<=to).GroupBy(x=>new {x.Category.Name,x.Type}).Select(g=>new {g.Key.Name,g.Key.Type,amount=g.Sum(x=>x.Amount)}).OrderByDescending(x=>x.amount).ToListAsync());});
app.MapGet("/api/analytics",[Authorize] async(HttpContext ctx,CashDb db,ICashboxAccess access,long cashboxId,DateOnly from,DateOnly to)=>{await access.Require(ctx.UserId(),cashboxId,ctx.RequestAborted);return Results.Ok(await db.Operations.Where(x=>x.CashboxId==cashboxId && x.Status=="posted" && x.Date>=from && x.Date<=to).GroupBy(x=>new {x.Date,x.Type}).Select(g=>new {g.Key.Date,g.Key.Type,amount=g.Sum(x=>x.Amount)}).OrderBy(x=>x.Date).ToListAsync());});
}
}
