using FaizaDistribution.Application;
using FaizaDistribution.Application.Analytics;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Analytics;

/// <summary>
/// One KPI with its evidence. <c>Value</c> is null when <c>Available</c> is false; <c>Reason</c> then says why.
/// <c>Formula</c> is the exact calculation and <c>Source</c> names the tables and filters. Money values are in
/// <c>Unit</c> (currency code); quantities in base units. Values are decimals serialized as strings.
/// </summary>
public sealed record Kpi(string Code, string Domain, string Title, decimal? Value, string Unit, string Formula, string Source,
    DateOnly From, DateOnly To, bool Available, string? Reason = null);

public sealed record KpiReport(DateOnly From, DateOnly To, long? BranchId, IReadOnlyList<Kpi> Kpis, DateTime ComputedAt);

/// <summary>
/// Read-only corporate KPIs for the dashboard (displayed by the frontend, Agent 01). Restricted to the caller's
/// cashboxes and branches; debt KPIs only for roles that see debts. Modules not in this build report Available=false.
/// </summary>
public sealed class BiService(CashDb db, IBalanceService balances, IDistributionAnalyticsSource distribution, AnalyticsService analytics, AnalyticsCache cache)
{
    private const string Posted = "Operations: Status='posted', TransferId IS NULL";

    public Task<KpiReport> KpisAsync(AnalyticsScope scope, DateOnly from, DateOnly to, long? branchId, CancellationToken ct) =>
        cache.GetOrAddAsync($"bi|{AnalyticsCache.ScopeKey(scope)}|{from:O}|{to:O}|{branchId}", token => ComputeAsync(scope, from, to, branchId, token), ct);

    private async Task<KpiReport> ComputeAsync(AnalyticsScope scope, DateOnly from, DateOnly to, long? branchId, CancellationToken ct)
    {
        var kpis = new List<Kpi>();
        var boxes = await db.Cashboxes.AsNoTracking()
            .Where(x => scope.Cashboxes.Contains(x.Id) && (branchId == null || x.BranchId == branchId))
            .Select(x => new { x.Id, Currency = x.Currency.Code }).ToListAsync(ct);
        var ids = boxes.Select(x => x.Id).ToArray();
        var currencyOf = boxes.ToDictionary(x => x.Id, x => x.Currency);
        var branches = branchId is { } b ? [b] : scope.Branches;

        // Finance: income, expense, net flow per currency.
        var flows = await db.Operations.AsNoTracking()
            .Where(x => ids.Contains(x.CashboxId) && x.Status == "posted" && x.TransferId == null && x.Date >= from && x.Date <= to)
            .GroupBy(x => new { x.CashboxId, x.Type }).Select(g => new { g.Key.CashboxId, g.Key.Type, Amount = g.Sum(x => x.Amount) }).ToListAsync(ct);
        foreach (var currency in boxes.Select(x => x.Currency).Distinct().Order())
        {
            var income = flows.Where(x => x.Type == "income" && currencyOf[x.CashboxId] == currency).Sum(x => x.Amount);
            var expense = flows.Where(x => x.Type == "expense" && currencyOf[x.CashboxId] == currency).Sum(x => x.Amount);
            kpis.Add(new("finance.income." + currency, "finance", "Поступления", income, currency, "Σ Amount, Type='income', Date ∈ [from; to]", Posted, from, to, true));
            kpis.Add(new("finance.expense." + currency, "finance", "Расходы", expense, currency, "Σ Amount, Type='expense', Date ∈ [from; to]", Posted, from, to, true));
            kpis.Add(new("finance.net_flow." + currency, "finance", "Чистый денежный поток", income - expense, currency, "Поступления − Расходы", Posted, from, to, true));
        }

        // Cash balances at the end of the period (IBalanceService: openings + posted income − posted expense).
        var ending = await balances.AtAsync(ids, to, ct);
        foreach (var currency in boxes.GroupBy(x => x.Currency).OrderBy(x => x.Key))
            kpis.Add(new("cash.balance." + currency.Key, "cash", "Денежный остаток", currency.Sum(x => ending[x.Id]), currency.Key,
                "Σ по кассам: остаток открытия (дата ≤ to) + Σ проведённых поступлений − Σ проведённых расходов (Date ≤ to)",
                "Openings, Operations: Status='posted' (IBalanceService.AtAsync)", to, to, true));

        // Debts.
        if (scope.CanViewDebts)
        {
            var debts = await db.Settlements.AsNoTracking()
                .Where(x => (x.Status == "open" || x.Status == "partially_paid") && (branches == null || x.BranchId == null || branches.Contains(x.BranchId.Value)))
                .GroupBy(x => new { x.Direction, Overdue = x.DueDate < to })
                .Select(g => new { g.Key.Direction, g.Key.Overdue, Amount = g.Sum(x => x.TotalAmount - x.PaidAmount), Count = g.Count() }).ToListAsync(ct);
            foreach (var (direction, title) in new[] { ("receivable", "Дебиторская задолженность"), ("payable", "Кредиторская задолженность") })
            {
                const string source = "Settlements: Status IN ('open','partially_paid'), филиал из доступных или без филиала";
                kpis.Add(new($"debts.{direction}.outstanding", "debts", title, debts.Where(x => x.Direction == direction).Sum(x => x.Amount), "TJS",
                    "Σ (TotalAmount − PaidAmount)", source, to, to, true));
                kpis.Add(new($"debts.{direction}.overdue", "debts", title + ", просрочено", debts.Where(x => x.Direction == direction && x.Overdue).Sum(x => x.Amount), "TJS",
                    "Σ (TotalAmount − PaidAmount), DueDate < to", source, to, to, true));
            }
        }
        else
            kpis.Add(new("debts", "debts", "Задолженности", null, "TJS", "—", "Settlements", to, to, false, "Просмотр задолженностей недоступен для вашей роли."));

        // Approvals waiting for a decision in the caller's cashboxes.
        var pending = await db.Operations.AsNoTracking().CountAsync(x => ids.Contains(x.CashboxId) && x.Status == "pending_approval", ct);
        kpis.Add(new("approvals.pending", "approvals", "Документы на согласовании", pending, "шт.", "count(*) Status='pending_approval'", "Operations в доступных кассах", to, to, true));

        // Purchases and warehouse (distribution module, read-only).
        if (distribution.Available)
        {
            var orders = await db.Set<PurchaseOrder>().AsNoTracking()
                .Where(x => (x.Status == "ordered" || x.Status == "partial") && (branches == null || branches.Contains(x.Warehouse.BranchId)))
                .Select(x => new { Overdue = x.ExpectedDate != null && x.ExpectedDate < to, Amount = x.Lines.Sum(l => (l.OrderedQuantity - l.ReceivedQuantity) * l.UnitPrice) })
                .ToListAsync(ct);
            kpis.Add(new("purchases.open_orders", "purchases", "Открытые заказы поставщикам", orders.Count, "шт.", "count(*) Status IN ('ordered','partial')", "DistPurchaseOrders", to, to, true));
            kpis.Add(new("purchases.open_amount", "purchases", "Сумма к поставке", orders.Sum(x => x.Amount), "TJS", "Σ (OrderedQuantity − ReceivedQuantity) × UnitPrice", "DistPurchaseOrderLines открытых заказов", to, to, true));
            kpis.Add(new("purchases.overdue_orders", "purchases", "Просроченные заказы", orders.Count(x => x.Overdue), "шт.", "ExpectedDate < to", "DistPurchaseOrders", to, to, true));

            var stock = await distribution.StockAsync(branches, ct);
            var lots = await distribution.LotsAsync(branches, ct);
            const string stockSource = "DistStockBalances: State='available', активные товары и склады доступных филиалов";
            kpis.Add(new("warehouse.available_units", "warehouse", "Доступный остаток", stock.Sum(x => x.Available), "ед.", "Σ (OnHand − Reserved)", stockSource, to, to, true));
            kpis.Add(new("warehouse.below_minimum", "warehouse", "Позиций ниже минимума", stock.Count(x => x.MinStock > 0 && x.Available < x.MinStock), "шт.", "count(товар, склад): доступно < MinStock", stockSource, to, to, true));
            kpis.Add(new("warehouse.expiring_30d", "warehouse", "Партий с истекающим сроком (30 дней)", lots.Count(x => x.ExpiryDate <= to.AddDays(30)), "шт.", "count(партия, склад): ExpiryDate ≤ to + 30, OnHand > 0", "DistStockBalances, DistStockLots", to, to.AddDays(30), true));
        }

        // Modules owned by Agent 02 that are not part of this build.
        foreach (var (code, title) in new[] { ("sales", "Продажи"), ("logistics", "Логистика"), ("marketing", "Маркетинг") })
            kpis.Add(new(code, code, title, null, "—", "—", "—", from, to, false, "Недостаточно данных: модуль не подключён в этой сборке."));

        // AI insights: number of signals by severity (same analytics as /api/analytics/finance).
        var finance = await analytics.FinanceAsync(scope, from, to, branchId, null, ct);
        foreach (var severity in new[] { "danger", "warning" })
            kpis.Add(new("ai.signals." + severity, "ai", severity == "danger" ? "AI-сигналы: критичные" : "AI-сигналы: требуют проверки",
                finance.Insights.Count(x => x.Severity == severity), "шт.", "count(insights) с Severity = '" + severity + "'",
                "GET /api/analytics/finance (статистические правила, не обученная модель)", from, to, true));

        return new(from, to, branchId, kpis, DateTime.UtcNow);
    }
}
