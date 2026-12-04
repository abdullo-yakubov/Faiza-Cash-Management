using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Казначейство: платёжный календарь, бюджеты, план-факт, прогноз разрывов, просрочки и уведомления.
// Плановые и прогнозные показатели всегда возвращаются отдельно от фактического остатка.
public static partial class ApiEndpoints
{
    static object PlannedView(PlannedPayment x) => new { x.Id, x.Direction, x.Date, x.Amount, x.Description, x.BranchId, x.CategoryId, x.CounterpartyId, x.SettlementId, x.Status, x.CancelReason, x.CreatedAt };

    static void MapTreasury(WebApplication app)
    {
        var g = app.MapGroup("/api/finance");

        g.MapGet("/planned-payments", [Authorize(Roles = FinanceReaders)] async (DateOnly? from, DateOnly? to, string? status, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var branches = await BranchScope.Allowed(ctx, db, access);
            var rows = await db.PlannedPayments.AsNoTracking().Where(p => (branches == null || p.BranchId == null || branches.Contains(p.BranchId.Value))
                    && (!from.HasValue || p.Date >= from) && (!to.HasValue || p.Date <= to) && (status == null || p.Status == status))
                .OrderBy(p => p.Date).ThenBy(p => p.Id).Take(1000).ToListAsync(ctx.RequestAborted);
            var today = Local.Today;
            return Results.Ok(rows.Select(p => new { payment = PlannedView(p), overdue = p.Status == "planned" && p.Date < today }));
        });
        g.MapPost("/planned-payments", [Authorize(Roles = FinanceWriters + "," + Manager)] async (PlannedPaymentInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var direction = x.Direction?.Trim().ToLowerInvariant();
            if (direction is not ("inflow" or "outflow") || !Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.Date < Local.Today.AddYears(-1) || x.Date > Local.Today.AddYears(5))
                return Results.Problem("Проверьте направление, дату и сумму платежа.", statusCode: 400);
            var description = FinanceLedger.Text(x.Description, 500, "Укажите назначение платежа (до 500 символов).");
            if (x.BranchId.HasValue || await BranchScope.Allowed(ctx, db, access) is not null) await RequireBranch(x.BranchId, ctx, db, access);
            var me = ctx.UserId();
            var saved = await db.PlannedPayments.AsNoTracking().SingleOrDefaultAsync(p => p.CreatedBy == me && p.RequestKey == x.RequestKey, ctx.RequestAborted);
            if (saved is not null)
                return saved.Direction == direction && saved.Date == x.Date && saved.Amount == x.Amount && saved.Description == description && saved.BranchId == x.BranchId && saved.CategoryId == x.CategoryId
                    && saved.CounterpartyId == x.CounterpartyId && saved.SettlementId == x.SettlementId ? Results.Ok(PlannedView(saved)) : Results.Problem("Ключ уже использован для другого запроса.", statusCode: 409);
            if (x.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == x.CategoryId && c.Type == (direction == "inflow" ? "income" : "expense"), ctx.RequestAborted)) return Results.Problem("Категория не найдена или другого типа.", statusCode: 400);
            if (x.CounterpartyId.HasValue && !await db.Counterparties.AnyAsync(c => c.Id == x.CounterpartyId, ctx.RequestAborted)) return Results.Problem("Контрагент не найден.", statusCode: 400);
            if (x.SettlementId.HasValue)
            {
                var s = await db.Settlements.AsNoTracking().SingleOrDefaultAsync(z => z.Id == x.SettlementId, ctx.RequestAborted);
                if (s is null || s.Status is "paid" or "cancelled" || (s.Direction == "receivable") != (direction == "inflow")) return Results.Problem("Задолженность не найдена, закрыта или другого направления.", statusCode: 400);
                if (x.Amount > s.TotalAmount - s.PaidAmount) return Results.Problem("Плановая сумма больше остатка задолженности.", statusCode: 400);
            }
            var payment = new PlannedPayment { Direction = direction!, Date = x.Date, Amount = x.Amount, Description = description, BranchId = x.BranchId, CategoryId = x.CategoryId, CounterpartyId = x.CounterpartyId, SettlementId = x.SettlementId, RequestKey = x.RequestKey, CreatedBy = me };
            db.PlannedPayments.Add(payment);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(me, "planned_payment_created", "planned_payment", payment.Id, new { payment.Direction, payment.Date, payment.Amount }, new AuditScope(BranchId: payment.BranchId));
            return Results.Created($"/api/finance/planned-payments/{payment.Id}", PlannedView(payment));
        });
        foreach (var (action, target) in new[] { ("complete", "done"), ("cancel", "cancelled") })
            g.MapPost($"/planned-payments/{{id:long}}/{action}", [Authorize(Roles = FinanceWriters + "," + Manager)] async (long id, TransitNoteInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
            {
                var note = target == "cancelled" ? FinanceLedger.Text(x.Note, 500, "Укажите причину отмены (до 500 символов).") : x.Note?.Trim();
                await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
                var p = await db.PlannedPayments.FromSqlInterpolated($"SELECT * FROM \"PlannedPayments\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ctx.RequestAborted);
                if (p is null) return Results.NotFound();
                if (p.BranchId.HasValue) await RequireBranch(p.BranchId, ctx, db, access);
                if (p.Status != "planned") return Results.Problem("Платёж уже исполнен или отменён.", statusCode: 409);
                (p.Status, p.CancelReason) = (target, target == "cancelled" ? note : null);
                await db.SaveChangesAsync(ctx.RequestAborted);
                await audit.Add(ctx.UserId(), "planned_payment_" + target, "planned_payment", id, new { note });
                await tx.CommitAsync(ctx.RequestAborted);
                return Results.Ok(PlannedView(p));
            });

        g.MapGet("/budgets", [Authorize(Roles = FinanceReaders)] async (DateOnly month, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var branches = await BranchScope.Allowed(ctx, db, access);
            var start = MonthStart(month);
            return Results.Ok(await db.Budgets.AsNoTracking().Where(b => b.Month == start && (branches == null || b.BranchId == null || branches.Contains(b.BranchId.Value)))
                .Select(b => new { b.Id, b.BranchId, b.CategoryId, b.Month, b.Amount, b.UpdatedAt }).ToListAsync(ctx.RequestAborted));
        });
        g.MapPut("/budgets", [Authorize(Roles = FinanceWriters + "," + Manager)] async (BudgetInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            if (!Money.IsValidBalance(x.Amount) || x.Month == DateOnly.MinValue) return Results.Problem("Проверьте месяц и сумму бюджета.", statusCode: 400);
            if (x.BranchId.HasValue || await BranchScope.Allowed(ctx, db, access) is not null) await RequireBranch(x.BranchId, ctx, db, access);
            if (!await db.Categories.AnyAsync(c => c.Id == x.CategoryId, ctx.RequestAborted)) return Results.Problem("Категория не найдена.", statusCode: 400);
            var month = MonthStart(x.Month);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var budget = await db.Budgets.SingleOrDefaultAsync(b => b.BranchId == x.BranchId && b.CategoryId == x.CategoryId && b.Month == month, ctx.RequestAborted);
            var before = budget?.Amount;
            if (budget is null) db.Budgets.Add(budget = new Budget { BranchId = x.BranchId, CategoryId = x.CategoryId, Month = month });
            (budget.Amount, budget.UpdatedBy, budget.UpdatedAt) = (x.Amount, ctx.UserId(), DateTime.UtcNow);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "budget_set", "budget", budget.Id, new { x.BranchId, x.CategoryId, month, before, after = x.Amount }, new AuditScope(BranchId: x.BranchId));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { budget.Id, budget.BranchId, budget.CategoryId, budget.Month, budget.Amount });
        });

        // План-факт: бюджет статьи против проведённых документов касс и банковских строк этой статьи (сторно уменьшают факт).
        g.MapGet("/plan-fact", [Authorize(Roles = FinanceReaders)] async (DateOnly from, DateOnly to, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access) =>
            Results.Ok(await PlanFact(MonthStart(from), MonthStart(to), branchId, ctx, db, access)));
        g.MapGet("/reports/plan-fact.csv", [Authorize(Roles = FinanceReaders)] async (DateOnly from, DateOnly to, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var rows = await PlanFact(MonthStart(from), MonthStart(to), branchId, ctx, db, access);
            ExportLimit(rows.Count);
            await audit.Add(ctx.UserId(), "report_exported", "budget", null, new { report = "plan-fact", from, to, branchId, rows = rows.Count });
            return Csv.File($"plan-fact-{from:yyyyMM}-{to:yyyyMM}.csv", ["Месяц", "Статья", "Тип", "План", "Факт", "Отклонение", "Исполнение, %"],
                rows.Select(r => new object?[] { r.Month.ToString("yyyy-MM"), r.Category, r.Type, r.Plan, r.Fact, r.Variance, r.Percent?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) }));
        });

        // Прогноз разрывов: фактический остаток (кассы + счета в валюте организации) + плановые платежи + ожидаемые погашения долгов.
        g.MapGet("/forecast", [Authorize(Roles = FinanceReaders)] async (int? days, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, IBankingService banking) =>
        {
            var branches = await BranchScope.Allowed(ctx, db, access);
            if (branchId.HasValue) await RequireBranch(branchId, ctx, db, access);
            var today = Local.Today;
            var org = await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
            var allowedBoxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var boxes = await db.Cashboxes.AsNoTracking().Where(c => allowedBoxes.Contains(c.Id) && c.Currency.Code == org.Currency && (!branchId.HasValue || c.BranchId == branchId)).Select(c => c.Id).ToListAsync(ctx.RequestAborted);
            var accounts = await (await VisibleAccounts(ctx, db, access)).Where(a => a.Currency.Code == org.Currency && (!branchId.HasValue || a.BranchId == branchId)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
            var cash = (await balances.AtAsync(boxes, today, ctx.RequestAborted)).Values.Sum();
            var bank = (await banking.Balances(accounts, today, ctx.RequestAborted)).Values.Sum();
            var inTransit = await db.CashTransits.AsNoTracking().Where(t => t.Status == TransitRules.InTransit && boxes.Contains(t.SourceCashboxId)).SumAsync(t => (decimal?)t.Amount, ctx.RequestAborted) ?? 0m;
            bool InScope(long? b) => branchId.HasValue ? b == branchId : branches is null || b is null || branches.Contains(b.Value);
            var planned = (await db.PlannedPayments.AsNoTracking().Where(p => p.Status == "planned").ToListAsync(ctx.RequestAborted)).Where(p => InScope(p.BranchId)).ToList();
            var plannedSettlements = planned.Where(p => p.SettlementId.HasValue).Select(p => p.SettlementId!.Value).ToHashSet();
            var debts = (await db.Settlements.AsNoTracking().Outstanding().ToListAsync(ctx.RequestAborted)).Where(s => InScope(s.BranchId) && !plannedSettlements.Contains(s.Id)).ToList();
            var items = planned.Select(p => new ForecastItem(p.Date, p.Direction == "inflow" ? p.Amount : 0, p.Direction == "outflow" ? p.Amount : 0, "planned"))
                .Concat(debts.Select(s => new ForecastItem(s.DueDate, s.Direction == "receivable" ? s.TotalAmount - s.PaidAmount : 0, s.Direction == "payable" ? s.TotalAmount - s.PaidAmount : 0, "settlement")))
                .Concat(inTransit > 0 ? [new ForecastItem(today, inTransit, 0, "in_transit")] : []);
            var plan = ForecastRules.Build(cash + bank, today, days ?? 30, items);
            return Results.Ok(new
            {
                kind = "forecast", note = "Прогноз, а не фактический остаток: включает плановые платежи и ожидаемые погашения долгов.", currency = org.Currency,
                actual = new { cash, bank, total = cash + bank, date = today }, inTransit,
                overdue = new { receivable = debts.Where(s => s.Direction == "receivable" && s.DueDate < today).Sum(s => s.TotalAmount - s.PaidAmount), payable = debts.Where(s => s.Direction == "payable" && s.DueDate < today).Sum(s => s.TotalAmount - s.PaidAmount), planned = planned.Count(p => p.Date < today) },
                firstGap = plan.FirstOrDefault(d => d.Gap)?.Date, minimum = plan.Min(d => d.Balance), days = plan
            });
        });

        // Уведомления сотрудника: документы на согласование, отклонённые заявки, просрочки, деньги в пути к его кассам.
        g.MapGet("/notifications", [Authorize] async (HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var me = ctx.UserId();
            var boxes = await access.AllowedCashboxes(me, ctx.RequestAborted);
            var approver = ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager);
            var today = Local.Today;
            var pending = approver ? await db.Operations.AsNoTracking().Where(o => o.Status == ApprovalRules.Pending && boxes.Contains(o.CashboxId) && o.CreatedBy != me
                && !db.Approvals.Any(a => a.OperationId == o.Id && a.ActorId == me && a.Action == "approved_level")).CountAsync(ctx.RequestAborted) : 0;
            var rejected = await db.Operations.AsNoTracking().CountAsync(o => o.CreatedBy == me && o.Status == ApprovalRules.Rejected, ctx.RequestAborted);
            var incoming = await db.CashTransits.AsNoTracking().CountAsync(t => t.Status == TransitRules.InTransit && t.TargetCashboxId != null && boxes.Contains(t.TargetCashboxId.Value), ctx.RequestAborted);
            var discrepancies = ctx.User.IsInRole(Accountant) ? await db.CashTransits.AsNoTracking().CountAsync(t => t.Status == TransitRules.Discrepancy && (boxes.Contains(t.SourceCashboxId) || t.TargetCashboxId != null && boxes.Contains(t.TargetCashboxId.Value)), ctx.RequestAborted) : 0;
            var debtReader = ctx.User.IsInRole(Admin) || ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager);
            var branches = await BranchScope.Allowed(ctx, db, access);
            var overdueDebts = debtReader ? await db.Settlements.AsNoTracking().Visible(branches).Outstanding().CountAsync(s => s.DueDate < today, ctx.RequestAborted) : 0;
            var overduePlanned = debtReader ? await db.PlannedPayments.AsNoTracking().CountAsync(p => p.Status == "planned" && p.Date < today && (branches == null || p.BranchId == null || branches.Contains(p.BranchId.Value)), ctx.RequestAborted) : 0;
            var items = new List<object>();
            void Add(string code, int count, string text, string link) { if (count > 0) items.Add(new { code, count, text, link }); }
            Add("approvals_pending", pending, "Документы ждут вашего согласования", "#/approvals");
            Add("operations_rejected", rejected, "Ваши документы отклонены", "#/approvals");
            Add("transits_incoming", incoming, "Деньги в пути в вашу кассу", "#/finance");
            Add("transits_discrepancy", discrepancies, "Расхождения при приёме денег", "#/finance");
            Add("settlements_overdue", overdueDebts, "Просроченные задолженности", "#/debts");
            Add("planned_overdue", overduePlanned, "Просроченные плановые платежи", "#/finance");
            return Results.Ok(new { total = items.Count, items });
        });
    }

    sealed record PlanFactRow(DateOnly Month, long CategoryId, string Category, string Type, long? BranchId, decimal Plan, decimal Fact, decimal Variance, decimal? Percent);

    static async Task<List<PlanFactRow>> PlanFact(DateOnly from, DateOnly to, long? branchId, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (from > to || to.Year * 12 + to.Month - (from.Year * 12 + from.Month) > 36) throw new BusinessException("Период план-факта — до 36 месяцев.", 400);
        var branches = await BranchScope.Allowed(ctx, db, access);
        if (branchId.HasValue) await RequireBranch(branchId, ctx, db, access);
        var end = to.AddMonths(1).AddDays(-1);
        var budgets = await db.Budgets.AsNoTracking().Where(b => b.Month >= from && b.Month <= to && b.BranchId == branchId && (branches == null || b.BranchId == null || branches.Contains(b.BranchId.Value))).ToListAsync(ctx.RequestAborted);
        var categoryIds = budgets.Select(b => b.CategoryId).Distinct().ToArray();
        var categories = await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ctx.RequestAborted);
        var allowedBoxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        var cashFacts = await db.Operations.AsNoTracking().Where(o => o.Status == "posted" && categoryIds.Contains(o.CategoryId) && o.Date >= from && o.Date <= end && allowedBoxes.Contains(o.CashboxId)
                && (!branchId.HasValue || db.Cashboxes.Any(c => c.Id == o.CashboxId && c.BranchId == branchId)))
            .GroupBy(o => new { o.CategoryId, o.Date.Year, o.Date.Month }).Select(g => new { g.Key.CategoryId, g.Key.Year, g.Key.Month, Income = g.Sum(o => o.Type == "income" ? o.Amount : 0m), Expense = g.Sum(o => o.Type == "expense" ? o.Amount : 0m) })
            .ToListAsync(ctx.RequestAborted);
        var accounts = await (await VisibleAccounts(ctx, db, access)).Where(a => !branchId.HasValue || a.BranchId == branchId).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
        var bankFacts = await db.BankTransactions.AsNoTracking().Where(t => t.CategoryId != null && categoryIds.Contains(t.CategoryId.Value) && t.Date >= from && t.Date <= end && accounts.Contains(t.BankAccountId))
            .GroupBy(t => new { CategoryId = t.CategoryId!.Value, t.Date.Year, t.Date.Month }).Select(g => new { g.Key.CategoryId, g.Key.Year, g.Key.Month, Income = g.Sum(t => t.Type == "income" ? t.Amount : 0m), Expense = g.Sum(t => t.Type == "expense" ? t.Amount : 0m) })
            .ToListAsync(ctx.RequestAborted);
        return budgets.OrderBy(b => b.Month).ThenBy(b => b.CategoryId).Select(b =>
        {
            var category = categories[b.CategoryId];
            decimal Net(decimal income, decimal expense) => category.Type == "expense" ? expense - income : income - expense;
            var fact = cashFacts.Where(f => f.CategoryId == b.CategoryId && f.Year == b.Month.Year && f.Month == b.Month.Month).Sum(f => Net(f.Income, f.Expense))
                + bankFacts.Where(f => f.CategoryId == b.CategoryId && f.Year == b.Month.Year && f.Month == b.Month.Month).Sum(f => Net(f.Income, f.Expense));
            return new PlanFactRow(b.Month, b.CategoryId, category.Name, category.Type, b.BranchId, b.Amount, fact, fact - b.Amount, b.Amount == 0 ? null : decimal.Round(fact * 100 / b.Amount, 1));
        }).ToList();
    }
}
