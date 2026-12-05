using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Задолженности (Aging Report, акт сверки), денежный поток по статьям и независимая сверка целостности на уровне БД.
public static partial class ApiEndpoints
{
    sealed record AgingRow(long SettlementId, long CounterpartyId, string Counterparty, string Direction, string BasisReference, DateOnly DueDate, decimal Remaining, int DaysOverdue, string Bucket, string? Responsible, long? BranchId);

    static async Task<List<AgingRow>> Aging(DateOnly date, string? direction, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (direction is not (null or "receivable" or "payable")) throw new BusinessException("Направление: receivable или payable.", 400);
        var branches = await BranchScope.Allowed(ctx, db, access);
        var rows = await db.Settlements.AsNoTracking().Visible(branches).Where(s => (direction == null || s.Direction == direction) && s.Status != "cancelled" && s.CreatedAt <= date.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .Select(s => new { s.Id, s.CounterpartyId, Counterparty = s.CounterpartyNameSnapshot ?? s.Counterparty.Name, s.Direction, s.BasisReference, s.DueDate, s.TotalAmount, s.BranchId, Responsible = s.Responsible == null ? null : s.Responsible.FullName })
            .ToListAsync(ctx.RequestAborted);
        var ids = rows.Select(r => r.Id).ToArray();
        // Остаток на дату отчёта: сумма долга минус распределения, сделанные не позже этой даты.
        var cutoff = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var paid = await db.PaymentAllocations.AsNoTracking().Where(a => ids.Contains(a.SettlementId) && a.CreatedAt < cutoff).GroupBy(a => a.SettlementId)
            .Select(g => new { g.Key, Paid = g.Sum(a => a.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Paid, ctx.RequestAborted);
        return rows.Select(r => new { r, remaining = r.TotalAmount - paid.GetValueOrDefault(r.Id) }).Where(x => x.remaining > 0)
            .Select(x => new AgingRow(x.r.Id, x.r.CounterpartyId, x.r.Counterparty, x.r.Direction, x.r.BasisReference, x.r.DueDate, x.remaining, AgingRules.DaysOverdue(x.r.DueDate, date), AgingRules.Bucket(x.r.DueDate, date), x.r.Responsible, x.r.BranchId))
            .OrderBy(x => x.Counterparty).ThenBy(x => x.DueDate).ToList();
    }

    static void MapDebtReports(WebApplication app)
    {
        var g = app.MapGroup("/api/finance");

        g.MapGet("/aging", [Authorize(Roles = DebtReaders)] async (DateOnly? date, string? direction, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var on = date ?? Local.Today;
            var rows = await Aging(on, direction, ctx, db, access);
            var byParty = rows.GroupBy(r => new { r.CounterpartyId, r.Counterparty, r.Direction }).Select(gr => new
            {
                gr.Key.CounterpartyId, gr.Key.Counterparty, gr.Key.Direction, total = gr.Sum(r => r.Remaining),
                buckets = AgingRules.Buckets.ToDictionary(b => b, b => gr.Where(r => r.Bucket == b).Sum(r => r.Remaining))
            }).OrderByDescending(x => x.total).ToList();
            return Results.Ok(new
            {
                date = on, buckets = AgingRules.Buckets,
                totals = new[] { "receivable", "payable" }.ToDictionary(d => d, d => AgingRules.Buckets.ToDictionary(b => b, b => rows.Where(r => r.Direction == d && r.Bucket == b).Sum(r => r.Remaining))),
                counterparties = byParty, settlements = rows
            });
        });
        g.MapGet("/reports/aging.csv", [Authorize(Roles = DebtReaders)] async (DateOnly? date, string? direction, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var on = date ?? Local.Today;
            var rows = await Aging(on, direction, ctx, db, access);
            ExportLimit(rows.Count);
            await audit.Add(ctx.UserId(), "report_exported", "settlement", null, new { report = "aging", date = on, direction, rows = rows.Count });
            return Csv.File($"aging-{on:yyyyMMdd}.csv", ["Контрагент", "Направление", "Основание", "Срок оплаты", "Дней просрочки", "Группа", "Остаток", "Ответственный"],
                rows.Select(r => new object?[] { r.Counterparty, r.Direction == "receivable" ? "Дебиторская" : "Кредиторская", r.BasisReference, r.DueDate, r.DaysOverdue, r.Bucket, r.Remaining, r.Responsible }));
        });

        // Акт сверки с контрагентом за период: начальное сальдо, начисления долгов, оплаты и конечное сальдо.
        // Сальдо > 0 — контрагент должен организации, < 0 — организация должна контрагенту.
        g.MapGet("/counterparties/{id:long}/reconciliation-act", [Authorize(Roles = DebtReaders)] async (long id, DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            if (from > to) return Results.Problem("Некорректный период.", statusCode: 400);
            var party = await db.Counterparties.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ctx.RequestAborted);
            if (party is null) return Results.NotFound();
            var branches = await BranchScope.Allowed(ctx, db, access);
            var settlements = await db.Settlements.AsNoTracking().Visible(branches).Where(s => s.CounterpartyId == id && s.Status != "cancelled")
                .Select(s => new { s.Id, s.Direction, s.BasisReference, s.TotalAmount, s.CreatedAt }).ToListAsync(ctx.RequestAborted);
            var ids = settlements.Select(s => s.Id).ToArray();
            var payments = await db.PaymentAllocations.AsNoTracking().Where(a => ids.Contains(a.SettlementId))
                .Select(a => new { a.SettlementId, a.Amount, a.CreatedAt, DocumentNumber = a.Operation != null ? a.Operation.DocumentNumber : a.BankTransaction!.Number, Date = a.Operation != null ? a.Operation.Date : a.BankTransaction!.Date }).ToListAsync(ctx.RequestAborted);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(BusinessClock.TimeZoneId);
            DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));
            var direction = settlements.ToDictionary(s => s.Id, s => s.Direction == "receivable" ? 1m : -1m);
            var entries = settlements.Select(s => new { date = Local(s.CreatedAt), document = "Задолженность: " + s.BasisReference, debit = s.Direction == "receivable" ? s.TotalAmount : 0m, credit = s.Direction == "payable" ? s.TotalAmount : 0m })
                .Concat(payments.Select(p => new { date = p.Date, document = "Оплата " + p.DocumentNumber, debit = direction[p.SettlementId] < 0 ? p.Amount : 0m, credit = direction[p.SettlementId] > 0 ? p.Amount : 0m }))
                .OrderBy(e => e.date).ToList();
            var opening = entries.Where(e => e.date < from).Sum(e => e.debit - e.credit);
            var period = entries.Where(e => e.date >= from && e.date <= to).ToList();
            var closing = opening + period.Sum(e => e.debit - e.credit);
            return Results.Ok(new
            {
                counterparty = new { party.Id, party.Name, party.TaxCode }, from, to, opening, entries = period, turnoverDebit = period.Sum(e => e.debit), turnoverCredit = period.Sum(e => e.credit), closing,
                note = "Управленческий акт сверки по данным расчётов системы. Печатная форма требует согласования с бухгалтером."
            });
        });

        // Денежный поток по статьям (управленческий, прямой метод): фактические движения касс и банковских счетов без внутренних перемещений.
        g.MapGet("/cash-flow", [Authorize(Roles = FinanceReaders)] async (DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access) =>
            Results.Ok(await CashFlow(from, to, ctx, db, access)));
        g.MapGet("/reports/cash-flow.csv", [Authorize(Roles = FinanceReaders)] async (DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var rows = await CashFlow(from, to, ctx, db, access);
            await audit.Add(ctx.UserId(), "report_exported", "operation", null, new { report = "cash-flow", from, to, rows = rows.Count });
            return Csv.File($"cash-flow-{from:yyyyMMdd}-{to:yyyyMMdd}.csv", ["Источник", "Статья", "Поступления", "Выплаты", "Сальдо"], rows.Select(r => new object?[] { r.Source, r.Category, r.Inflow, r.Outflow, r.Inflow - r.Outflow }));
        });

        // Независимая сверка: остатки пересчитываются SQL-запросом без IBalanceService и сравниваются со сменами и расчётами.
        // Только отчёт: исторические расхождения не исправляются автоматически (нужна отдельная процедура сверки).
        g.MapGet("/integrity", [Authorize(Roles = Admin + "," + Accountant + "," + Auditor)] async (HttpContext ctx, CashDb db, IBalanceService balances) =>
            Results.Ok(await FinanceIntegrity.Run(db, balances, ctx.RequestAborted)));
    }

    sealed record CashFlowRow(string Source, string Category, decimal Inflow, decimal Outflow);

    static readonly string[] InternalCategories = ["Межкассовые переводы", FinanceLedger.BankCategory, FinanceLedger.TransitCategory];

    static async Task<List<CashFlowRow>> CashFlow(DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (from > to) throw new BusinessException("Некорректный период.", 400);
        var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        var cash = await db.Operations.AsNoTracking().Where(o => o.Status == "posted" && boxes.Contains(o.CashboxId) && o.Date >= from && o.Date <= to && o.TransferId == null && !InternalCategories.Contains(o.Category.Name))
            .GroupBy(o => o.Category.Name).Select(g => new CashFlowRow("cash", g.Key, g.Sum(o => o.Type == "income" ? o.Amount : 0m), g.Sum(o => o.Type == "expense" ? o.Amount : 0m))).ToListAsync(ctx.RequestAborted);
        var accounts = await (await VisibleAccounts(ctx, db, access)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
        #if false
        var bank = await (from t in db.BankTransactions.AsNoTracking()
                          join c in db.Categories on t.CategoryId equals (long?)c.Id into cats
                          from c in cats.DefaultIfEmpty()
                          where (accounts.Contains(t.BankAccountId) && t.Date >= from && t.Date <= to && t.BankTransferId == null && t.CashBankMovementId == null && t.CashTransitId == null)
                          group t by c == null ? (t.Kind == "fee" ? "Банковские комиссии" : "Без статьи") : c.Name into g
                          select new CashFlowRow("bank", g.Key, g.Sum(t => t.Type == "income" ? t.Amount : 0m), g.Sum(t => t.Type == "expense" ? t.Amount : 0m))).ToListAsync(ctx.RequestAborted);
        #endif
        var bankRows = await db.BankTransactions.AsNoTracking()
            .Where(t => accounts.Contains(t.BankAccountId) && t.Date >= from && t.Date <= to && t.BankTransferId == null && t.CashBankMovementId == null && t.CashTransitId == null)
            .GroupBy(t => t.CategoryId)
            .Select(g => new { CategoryId = g.Key, Income = g.Sum(t => t.Type == "income" ? t.Amount : 0m), Expense = g.Sum(t => t.Type == "expense" ? t.Amount : 0m) })
            .ToListAsync(ctx.RequestAborted);
        var bank = bankRows.Select(x => new CashFlowRow("bank", x.CategoryId?.ToString() ?? "Без статьи", x.Income, x.Expense)).ToList();
        return cash.Concat(bank).OrderBy(r => r.Source).ThenBy(r => r.Category).ToList();
    }
}
