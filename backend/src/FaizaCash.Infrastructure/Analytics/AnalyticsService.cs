using System.Globalization;
using FaizaCash.Application;
using FaizaCash.Application.Analytics;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Infrastructure.Analytics;

public sealed record CurrencyForecast(string Currency, decimal CurrentBalance, int HorizonDays, ForecastResult Income, ForecastResult Expense, CashGap Gap);
public sealed record FinanceAnalytics(DateOnly From, DateOnly To, IReadOnlyList<Insight> Insights, IReadOnlyList<CurrencyForecast> Forecasts, IReadOnlyList<AgingBucket>? Aging, bool Truncated, string Disclaimer);
public sealed record ProductForecast(long ProductId, string Product, ForecastResult Demand);
public sealed record DistributionAnalytics(bool Available, string? Reason, DateOnly From, DateOnly To, IReadOnlyList<Insight> Insights, IReadOnlyList<StockoutRisk> Stockouts, IReadOnlyList<ExpiryRisk> Expiry, IReadOnlyList<Turnover> Turnover, IReadOnlyList<ProductForecast> Forecasts, object? Evaluation, string Disclaimer);

/// <summary>
/// Read-only analytics over posted documents. Every query is restricted to the cashboxes and branches in
/// <see cref="AnalyticsScope"/>, which the API computes on the server. Nothing here writes to the database.
/// </summary>
public sealed class AnalyticsService(CashDb db, IBalanceService balances, IDistributionAnalyticsSource distribution)
{
    public const int HistoryDays = 180;
    public const int HorizonDays = 30;
    public const int RowLimit = 20000;
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    private sealed record Box(long Id, long BranchId, string Branch, string Code, string Name, string Currency);

    private async Task<Box[]> Boxes(AnalyticsScope scope, long? branchId, long? cashboxId, CancellationToken ct) =>
        await db.Cashboxes.AsNoTracking()
            .Where(x => scope.Cashboxes.Contains(x.Id) && (branchId == null || x.BranchId == branchId) && (cashboxId == null || x.Id == cashboxId))
            .Select(x => new Box(x.Id, x.BranchId, x.Branch.Name, x.Code, x.Name, x.Currency.Code))
            .ToArrayAsync(ct);

    public static (DateOnly From, DateOnly To) Period(DateOnly today, DateOnly? from, DateOnly? to)
    {
        var end = to ?? today; var start = from ?? end.AddDays(-29);
        if (start > end || end.DayNumber - start.DayNumber > 366) throw new BusinessException("Укажите период не длиннее одного года.", 400);
        return (start, end);
    }

    public async Task<FinanceAnalytics> FinanceAsync(AnalyticsScope scope, DateOnly from, DateOnly to, long? branchId, long? cashboxId, CancellationToken ct)
    {
        var boxes = await Boxes(scope, branchId, cashboxId, ct);
        var ids = boxes.Select(x => x.Id).ToArray();
        var historyFrom = to.AddDays(-(HistoryDays - 1));
        var insights = new List<Insight>();

        // Daily totals per cashbox for forecasting and period comparison: aggregated in PostgreSQL.
        var daily = await db.Operations.AsNoTracking()
            .Where(x => ids.Contains(x.CashboxId) && x.Status == "posted" && x.TransferId == null && x.Date >= historyFrom && x.Date <= to)
            .GroupBy(x => new { x.CashboxId, x.Date, x.Type, x.CategoryId, Category = x.Category.Name })
            .Select(g => new { g.Key.CashboxId, g.Key.Date, g.Key.Type, g.Key.CategoryId, g.Key.Category, Amount = g.Sum(x => x.Amount), Count = g.Count() })
            .ToListAsync(ct);
        var boxById = boxes.ToDictionary(x => x.Id);
        var current = await balances.AtAsync(ids, to, ct);
        var forecasts = new List<CurrencyForecast>();

        foreach (var currency in boxes.GroupBy(x => x.Currency))
        {
            var inCurrency = currency.Select(x => x.Id).ToHashSet();
            var rows = daily.Where(x => inCurrency.Contains(x.CashboxId)).ToArray();
            var income = Forecasting.Forecast(Forecasting.Daily(rows.Where(x => x.Type == "income").Select(x => (x.Date, x.Amount)), historyFrom, to), HorizonDays);
            var expense = Forecasting.Forecast(Forecasting.Daily(rows.Where(x => x.Type == "expense").Select(x => (x.Date, x.Amount)), historyFrom, to), HorizonDays);
            var balance = currency.Sum(x => current[x.Id]);
            var gap = income.Sufficient && expense.Sufficient
                ? FinancialSignals.ProjectGap(balance, to, income.Values, expense.Values)
                : new CashGap(false, "Недостаточно данных: прогноз поступлений или расходов невозможен.", null, balance, null, []);
            forecasts.Add(new(currency.Key, balance, HorizonDays, income, expense, gap));
            if (gap.FirstGapDate is { } gapDate)
                insights.Add(new("forecast", "cash_gap", "danger", $"Возможный кассовый разрыв ({currency.Key})",
                    $"При текущем остатке {Money(balance)} и прогнозе движения остаток может стать отрицательным {gapDate:dd.MM.yyyy}; минимум {Money(gap.LowestBalance)}. {Disclaimers.Forecast}",
                    $"Прогноз поступлений: {income.Model}, расходов: {expense.Model}; проверка на отложенных {income.HoldoutDays} днях, сравнение с {income.Baseline}",
                    historyFrom, to, [new("metric", "balance", "Остаток на конец периода", Money(balance)), new("metric", "forecast_horizon", "Горизонт, дней", HorizonDays.ToString(Ru))], gap));

            Dynamics(insights, rows.Select(x => (x.Date, x.Type, x.Amount)), currency.Key, from, to);
            Overspend(insights, rows.Where(x => x.Type == "expense").Select(x => (x.Date, x.CategoryId, x.Category, x.Amount)), currency.Key, historyFrom, from, to);
            BranchDeviation(insights, rows.Where(x => x.Type == "expense" && x.Date >= from).GroupBy(x => boxById[x.CashboxId].BranchId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount)), boxes, currency.Key, from, to);
        }

        // Row-level checks: 90 days of history give each (type, category) group enough points for robust statistics.
        var detailFrom = to.AddDays(-89) < from ? to.AddDays(-89) : from;
        var points = await db.Operations.AsNoTracking()
            .Where(x => ids.Contains(x.CashboxId) && x.Status == "posted" && x.TransferId == null && !x.IsReversal && x.ReversalId == null && x.Date >= detailFrom && x.Date <= to)
            .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(RowLimit + 1)
            .Select(x => new OperationPoint(x.Id, x.CashboxId, 0, x.Date, x.Type, x.Amount, x.CategoryId, x.Category.Name, x.CounterpartyId, x.Description, x.DocumentNumber, x.CreatedAt))
            .ToListAsync(ct);
        var truncated = points.Count > RowLimit;
        if (truncated) points.RemoveAt(points.Count - 1);
        points = points.Select(x => x with { BranchId = boxById[x.CashboxId].BranchId }).ToList();

        foreach (var hit in FinancialSignals.Anomalies(points).Where(x => x.Operation.Date >= from).Take(10))
            insights.Add(new("insight", "unusual_amount", "warning", $"Необычная сумма: {hit.Operation.DocumentNumber ?? "№" + hit.Operation.Id}",
                $"{Kind(hit.Operation.Type)} {Money(hit.Operation.Amount)} по статье «{hit.Operation.Category}» заметно больше типичной суммы {Money(hit.GroupMedian)} (медиана {hit.GroupSize} документов). {Disclaimers.NotEvidence}",
                $"Модифицированный z-score (медиана и MAD), порог {FinancialSignals.AnomalyThreshold.ToString(Ru)}; z = {hit.RobustZ.ToString(Ru)}",
                detailFrom, to, [Doc(hit.Operation), new("metric", "group_median", "Медиана группы", Money(hit.GroupMedian))]));

        foreach (var pair in FinancialSignals.Duplicates(points.Where(x => x.Date >= from)).Take(10))
            insights.Add(new("insight", "possible_duplicate", "warning", "Возможный дубликат документа",
                $"{pair.First.DocumentNumber ?? "№" + pair.First.Id} и {pair.Second.DocumentNumber ?? "№" + pair.Second.Id}: одна касса, сумма {Money(pair.First.Amount)}, тот же контрагент или статья, разница {pair.DaysApart} дн., сходство назначения {pair.DescriptionSimilarity.ToString("P0", Ru)}. {Disclaimers.NotEvidence}",
                "Правило: совпадение кассы, вида, суммы и контрагента/статьи, разница дат ≤ 2 дней, сходство описаний по Жаккару ≥ 0,6",
                from, to, [Doc(pair.First), Doc(pair.Second)]));

        IReadOnlyList<AgingBucket>? aging = null;
        if (scope.CanViewDebts)
        {
            var debts = await db.Settlements.AsNoTracking()
                .Where(x => (x.Status == "open" || x.Status == "partially_paid") && (scope.Branches == null || x.BranchId == null || scope.Branches.Contains(x.BranchId.Value)) && (branchId == null || x.BranchId == null || x.BranchId == branchId))
                .Select(x => new { x.Id, x.DueDate, x.Direction, Outstanding = x.TotalAmount - x.PaidAmount, Name = x.CounterpartyNameSnapshot ?? x.Counterparty.Name, x.BasisReference })
                .ToListAsync(ct);
            aging = FinancialSignals.Aging(debts.Select(x => (x.DueDate, x.Outstanding)), to);
            foreach (var direction in debts.Where(x => x.DueDate < to && x.Outstanding > 0).GroupBy(x => x.Direction))
            {
                var top = direction.OrderByDescending(x => x.Outstanding).Take(5).ToArray();
                insights.Add(new("insight", direction.Key == "payable" ? "overdue_payables" : "overdue_receivables", "warning",
                    direction.Key == "payable" ? "Просроченная кредиторская задолженность" : "Просроченная дебиторская задолженность",
                    $"Просрочено {direction.Count()} задолженностей на {Money(direction.Sum(x => x.Outstanding))}. Крупнейшие: {string.Join("; ", top.Select(x => $"{x.Name} — {Money(x.Outstanding)}, срок {x.DueDate:dd.MM.yyyy}"))}.",
                    "Сравнение срока оплаты с датой окончания периода; остаток = сумма − оплачено",
                    to, to, top.Select(x => new InsightSource("settlement", x.Id.ToString(Ru), x.Name, Money(x.Outstanding))).ToArray()));
            }
        }

        if (boxes.Length == 0)
            insights.Add(new("insight", "no_access", "info", "Нет доступных касс", "Для анализа нужна хотя бы одна назначенная касса.", "—", from, to, []));
        return new(from, to, insights, forecasts, aging, truncated, Disclaimers.NotEvidence);
    }

    private static void Dynamics(List<Insight> insights, IEnumerable<(DateOnly Date, string Type, decimal Amount)> rows, string currency, DateOnly from, DateOnly to)
    {
        var length = to.DayNumber - from.DayNumber + 1;
        var previousFrom = from.AddDays(-length); var previousTo = from.AddDays(-1);
        var list = rows.ToArray();
        foreach (var type in new[] { "income", "expense" })
        {
            var now = list.Where(x => x.Type == type && x.Date >= from && x.Date <= to).Sum(x => x.Amount);
            var before = list.Where(x => x.Type == type && x.Date >= previousFrom && x.Date <= previousTo).Sum(x => x.Amount);
            if (before == 0 && now == 0) continue;
            var change = before == 0 ? (decimal?)null : Math.Round((now - before) / before * 100, 1);
            insights.Add(new("insight", type == "income" ? "income_dynamics" : "expense_dynamics", "info",
                $"{(type == "income" ? "Поступления" : "Расходы")} ({currency}): {(change is null ? "нет данных за прошлый период" : (change >= 0 ? "+" : "") + change.Value.ToString(Ru) + "%")}",
                $"{from:dd.MM.yyyy}–{to:dd.MM.yyyy}: {Money(now)}; предыдущий период {previousFrom:dd.MM.yyyy}–{previousTo:dd.MM.yyyy}: {Money(before)}.",
                "Сравнение сумм проведённых документов с предыдущим периодом той же длины (без внутренних перемещений)",
                previousFrom, to, [new("metric", type + "_current", "Текущий период", Money(now)), new("metric", type + "_previous", "Предыдущий период", Money(before))]));
        }
    }

    private static void Overspend(List<Insight> insights, IEnumerable<(DateOnly Date, long CategoryId, string Category, decimal Amount)> rows, string currency, DateOnly historyFrom, DateOnly from, DateOnly to)
    {
        var length = to.DayNumber - from.DayNumber + 1;
        var priorCount = Math.Min(6, (from.DayNumber - historyFrom.DayNumber) / length);
        if (priorCount < 3) return;
        var list = rows.ToArray();
        var categories = list.GroupBy(x => (x.CategoryId, x.Category)).Select(g => (
            g.Key.CategoryId, g.Key.Category,
            g.Where(x => x.Date >= from).Sum(x => x.Amount),
            Enumerable.Range(1, priorCount).Select(k => g.Where(x => x.Date >= from.AddDays(-k * length) && x.Date < from.AddDays(-(k - 1) * length)).Sum(x => x.Amount)).ToArray()));
        foreach (var hit in FinancialSignals.Overspending(categories).Take(5))
            insights.Add(new("insight", "overspend", "warning", $"Рост расходов по статье «{hit.Category}» ({currency})",
                $"За период {Money(hit.Current)}, в среднем за {hit.PriorPeriods} предыдущих периодов {Money(hit.PriorMean)} (σ = {Money(hit.PriorStdDev)}), рост {hit.ChangePercent.ToString(Ru)}%.",
                "Правило: сумма > среднее + 2σ и ≥ 120% среднего по предыдущим периодам той же длины",
                from.AddDays(-priorCount * length), to, [new("category", hit.CategoryId.ToString(Ru), hit.Category, Money(hit.Current))]));
    }

    private static void BranchDeviation(List<Insight> insights, Dictionary<long, decimal> expenseByBranch, Box[] boxes, string currency, DateOnly from, DateOnly to)
    {
        foreach (var hit in FinancialSignals.BranchDeviations(expenseByBranch))
        {
            var name = boxes.First(x => x.BranchId == hit.BranchId).Branch;
            insights.Add(new("insight", "branch_deviation", "warning", $"Филиал «{name}» отклоняется по расходам ({currency})",
                $"Расходы {Money(hit.Value)} при медиане филиалов {Money(hit.PeerMedian)}. {Disclaimers.NotEvidence}",
                $"Модифицированный z-score по филиалам, z = {hit.RobustZ.ToString(Ru)}", from, to,
                [new("branch", hit.BranchId.ToString(Ru), name, Money(hit.Value))]));
        }
    }

    public async Task<DistributionAnalytics> DistributionAsync(AnalyticsScope scope, DateOnly from, DateOnly to, CancellationToken ct)
    {
        const string disclaimer = Disclaimers.Forecast;
        if (!distribution.Available)
            return new(false, "Недостаточно данных: складской модуль не подключён в этой сборке.", from, to, [], [], [], [], [], null, disclaimer);
        var historyFrom = to.AddDays(-(HistoryDays - 1));
        var shipments = await distribution.ShipmentsAsync(scope.Branches, historyFrom, to, ct);
        var stock = await distribution.StockAsync(scope.Branches, ct);
        var lots = await distribution.LotsAsync(scope.Branches, ct);
        var hasShipments = shipments.Count > 0;
        if (!hasShipments && stock.Count == 0 && lots.Count == 0)
            return new(false, "Нет складских данных или подтверждённых доставок за последние 180 дней.", from, to, [], [], [], [], [], null, disclaimer);

        var names = stock.Select(x => (x.ProductId, x.Product)).Concat(lots.Select(x => (x.ProductId, x.Product))).DistinctBy(x => x.ProductId).ToDictionary(x => x.ProductId, x => x.Product);
        var forecasts = new List<ProductForecast>();
        var demand = new Dictionary<long, double>();
        foreach (var product in shipments.GroupBy(x => x.ProductId))
        {
            var result = Forecasting.Forecast(Forecasting.Daily(product.Select(x => (x.Date, x.Quantity)), historyFrom, to), HorizonDays);
            forecasts.Add(new(product.Key, names.GetValueOrDefault(product.Key, "#" + product.Key), result));
            // Without a validated forecast, demand falls back to the plain 28-day average.
            demand[product.Key] = result.Sufficient ? result.Values.Average() : (double)product.Where(x => x.Date > to.AddDays(-28)).Sum(x => x.Quantity) / 28;
        }

        var stockouts = stock.Select(x => DistributionSignals.Stockout(x, demand.GetValueOrDefault(x.ProductId))).Where(x => x.Level != "low").OrderBy(x => x.DaysOfCover ?? 0).ToList();
        var expiry = DistributionSignals.Expiry(lots, demand, to);
        var periodDays = to.DayNumber - from.DayNumber + 1;
        var turnover = hasShipments
            ? stock.GroupBy(x => x.ProductId).Select(g => DistributionSignals.TurnoverOf(g.Key, shipments.Where(x => x.ProductId == g.Key && x.Date >= from).Sum(x => x.Quantity), g.Sum(x => x.Available), periodDays)).ToList()
            : [];
        var insights = new List<Insight>();
        foreach (var risk in stockouts.Where(x => x.Level == "high").Take(10))
            insights.Add(!hasShipments
                ? new("fact", "stockout_risk", "danger", $"Остаток ниже минимума: {risk.Stock.Product}",
                    $"Доступно {risk.Stock.Available.ToString(Ru)} при минимуме {risk.Stock.MinStock.ToString(Ru)}.",
                    "Сравнение текущего доступного остатка с минимальным остатком", to, to,
                    [new("product", risk.Stock.ProductId.ToString(Ru), risk.Stock.Product), new("warehouse", risk.Stock.WarehouseId.ToString(Ru), "Склад")])
                : new("forecast", "stockout_risk", "danger", $"Риск дефицита: {risk.Stock.Product}",
                $"Доступно {risk.Stock.Available.ToString(Ru)}; прогноз спроса {risk.DailyDemand.ToString(Ru)} в день; запаса на {(risk.DaysOfCover?.ToString(Ru) ?? "—")} дн. при сроке поставки {risk.Stock.LeadTimeDays ?? DistributionSignals.DefaultLeadTimeDays} дн. {disclaimer}",
                "Дни покрытия = доступный остаток / прогноз дневного спроса; сравнение со сроком поставки и минимальным остатком",
                historyFrom, to, [new("product", risk.Stock.ProductId.ToString(Ru), risk.Stock.Product), new("warehouse", risk.Stock.WarehouseId.ToString(Ru), "Склад")]));
        foreach (var risk in expiry.Take(10))
            insights.Add(!hasShipments
                ? new("fact", "expiry_risk", risk.DaysToExpiry <= 7 ? "danger" : "warning", $"Срок годности: {risk.Lot.Product}",
                    $"Остаток партии: {risk.Lot.Quantity.ToString(Ru)}. Годна до {risk.Lot.ExpiryDate:dd.MM.yyyy}.",
                    "Срок годности партии из складского учёта", to, risk.Lot.ExpiryDate,
                    [new("lot", risk.Lot.LotId.ToString(Ru), risk.Lot.Product)])
                : new("forecast", "expiry_risk", risk.DaysToExpiry <= 7 ? "danger" : "warning", $"Риск истечения срока: {risk.Lot.Product}",
                $"Партия до {risk.Lot.ExpiryDate:dd.MM.yyyy} ({risk.DaysToExpiry} дн.): {risk.Lot.Quantity.ToString(Ru)}, при прогнозном спросе может не продаться {risk.AtRisk.ToString(Ru)}. {disclaimer}",
                "FIFO по сроку годности: партия расходуется прогнозным спросом до даты истечения",
                to, risk.Lot.ExpiryDate, [new("lot", risk.Lot.LotId.ToString(Ru), risk.Lot.Product)]));

        var sufficient = forecasts.Where(x => x.Demand.Sufficient).ToArray();
        var evaluation = new
        {
            products = forecasts.Count,
            validated = sufficient.Length,
            beatBaseline = sufficient.Count(x => x.Demand.BeatsBaseline),
            insufficient = forecasts.Count - sufficient.Length,
            meanMaeChosen = sufficient.Length == 0 ? (double?)null : Math.Round(sufficient.Average(x => x.Demand.Scores.Single(s => s.Model == x.Demand.Model).Mae), 3),
            meanMaeBaseline = sufficient.Length == 0 ? (double?)null : Math.Round(sufficient.Average(x => x.Demand.Scores.Single(s => s.Model == x.Demand.Baseline).Mae), 3),
        };
        return new(true, hasShipments ? null : "Остатки доступны. Для прогноза спроса и оборачиваемости нужны подтверждённые доставки.",
            from, to, insights, stockouts, expiry, turnover, forecasts.OrderBy(x => x.Product).Take(200).ToList(), evaluation, disclaimer);
    }

    private static InsightSource Doc(OperationPoint x) => new("operation", x.Id.ToString(Ru), x.DocumentNumber ?? "№" + x.Id, Money(x.Amount));
    private static string Kind(string type) => type == "income" ? "Поступление" : "Расход";
    public static string Money(decimal value) => value.ToString("N2", Ru);
}
