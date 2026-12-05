using System.Globalization;
using FaizaDistribution.Application.Analytics;
using FaizaDistribution.Application.Automation;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure.Analytics;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FaizaDistribution.Infrastructure.Automation;

/// <summary>Counts unhandled server errors for the error monitor (incremented by the API exception handler).</summary>
public sealed class ServerErrorCounter
{
    private long total;
    public long Total => Interlocked.Read(ref total);
    public void Increment() => Interlocked.Increment(ref total);
}

/// <summary>Debts due within 3 days and debts overdue by more than 90 days, by branch.</summary>
public sealed class DebtControlJob : IAutomationJob
{
    public string Name => "debt-control";
    public string Description => "Контроль задолженностей: срок оплаты в ближайшие 3 дня и просрочка более 90 дней";
    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<CashDb>();
        var today = BusinessClock.Today;
        var rows = await db.Settlements.AsNoTracking()
            .Where(x => (x.Status == "open" || x.Status == "partially_paid") && (x.DueDate <= today.AddDays(3)))
            .GroupBy(x => new { x.BranchId, x.Direction, Soon = x.DueDate >= today, Old = x.DueDate < today.AddDays(-90) })
            .Select(g => new { g.Key.BranchId, g.Key.Direction, g.Key.Soon, g.Key.Old, Count = g.Count(), Amount = g.Sum(x => x.TotalAmount - x.PaidAmount) })
            .ToListAsync(ct);
        var alerts = new List<AutomationAlert>();
        foreach (var r in rows.Where(x => x.Soon))
            alerts.Add(new(Name, "debt_due_soon", "info",
                $"{(r.Direction == "payable" ? "Оплатить поставщикам" : "Ожидается оплата от клиентов")} в ближайшие 3 дня: {r.Count} на {AnalyticsService.Money(r.Amount)}.", "finance", r.BranchId));
        foreach (var r in rows.Where(x => x.Old))
            alerts.Add(new(Name, "debt_overdue_90", "danger",
                $"{(r.Direction == "payable" ? "Кредиторская" : "Дебиторская")} задолженность просрочена более 90 дней: {r.Count} на {AnalyticsService.Money(r.Amount)}.", "finance", r.BranchId));
        return new($"Проверено групп: {rows.Count}", alerts);
    }
}

/// <summary>Stock below minimum and lots expiring within 14 days, by branch.</summary>
public sealed class StockControlJob : IAutomationJob
{
    public const int ExpiryDays = 14;
    public string Name => "stock-control";
    public string Description => "Контроль дефицита и сроков годности (14 дней)";
    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var source = services.GetRequiredService<IDistributionAnalyticsSource>();
        if (!source.Available) return new("Складской модуль не подключён.", []);
        var today = BusinessClock.Today;
        var stock = await source.StockAsync(null, ct);
        var lots = await source.LotsAsync(null, ct);
        var alerts = new List<AutomationAlert>();
        foreach (var branch in stock.Where(x => x.MinStock > 0 && x.Available < x.MinStock).GroupBy(x => x.BranchId))
            alerts.Add(new(Name, "stock_below_minimum", "warning", $"Товаров ниже минимального остатка: {branch.Select(x => x.ProductId).Distinct().Count()}.", "stock", branch.Key));
        foreach (var branch in lots.Where(x => x.ExpiryDate <= today.AddDays(ExpiryDays)).GroupBy(x => x.BranchId))
        {
            var expired = branch.Count(x => x.ExpiryDate < today);
            alerts.Add(new(Name, "lots_expiring", expired > 0 ? "danger" : "warning",
                $"Партий со сроком годности до {today.AddDays(ExpiryDays):dd.MM.yyyy}: {branch.Count()}, из них просрочено: {expired}.", "stock", branch.Key));
        }
        return new($"Позиций остатков: {stock.Count}, партий со сроком: {lots.Count}", alerts);
    }
}

/// <summary>Purchase orders past their expected date and not fully received.</summary>
public sealed class OverduePurchaseOrdersJob : IAutomationJob
{
    public string Name => "purchase-orders-overdue";
    public string Description => "Контроль просроченных заказов поставщикам";
    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<CashDb>();
        var today = BusinessClock.Today;
        var rows = await db.Set<PurchaseOrder>().AsNoTracking()
            .Where(x => (x.Status == "ordered" || x.Status == "partial") && x.ExpectedDate != null && x.ExpectedDate < today)
            .GroupBy(x => x.Warehouse.BranchId).Select(g => new { BranchId = g.Key, Count = g.Count() }).ToListAsync(ct);
        return new($"Филиалов с просрочкой: {rows.Count}", rows.Select(r =>
            new AutomationAlert(Name, "purchase_orders_overdue", "warning", $"Заказов поставщикам с истёкшим ожидаемым сроком поставки: {r.Count}.", "stock", r.BranchId)).ToList());
    }
}

/// <summary>Last successful backup: failure or overdue copy.</summary>
public sealed class BackupMonitorJob(AutomationState state) : IAutomationJob
{
    public string Name => "backup-monitor";
    public string Description => "Контроль последней успешной резервной копии";
    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var backups = services.GetRequiredService<BackupService>();
        var status = await backups.StatusAsync(ct);
        var alerts = new List<AutomationAlert>();
        if (status.Status == "failed")
            alerts.Add(new(Name, "backup_failed", "danger", "Последняя попытка резервного копирования завершилась ошибкой.", "admin", null));
        if (AutomationRules.BackupOverdue(DateTime.UtcNow, status.LastSuccessfulAt, status.IntervalHours, state.StartedAt.UtcDateTime))
            alerts.Add(new(Name, "backup_overdue", "danger",
                status.LastSuccessfulAt is { } last ? $"Последняя успешная копия создана {last.ToLocalTime():dd.MM.yyyy HH:mm}: дольше двух интервалов." : "Успешной резервной копии ещё нет.", "admin", null));
        return new($"Статус копирования: {status.Status}", alerts);
    }
}

/// <summary>Unhandled server errors since the previous run.</summary>
public sealed class ErrorMonitorJob(ServerErrorCounter counter) : IAutomationJob
{
    private long seen = -1;
    public string Name => "error-monitor";
    public string Description => "Мониторинг необработанных ошибок сервера";
    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var total = counter.Total;
        var previous = Interlocked.Exchange(ref seen, total);
        var delta = previous < 0 ? total : total - previous;
        IReadOnlyList<AutomationAlert> alerts = delta > 0
            ? [new(Name, "server_errors", "danger", $"Необработанных ошибок сервера за последние {Interval.TotalMinutes.ToString(CultureInfo.InvariantCulture)} мин: {delta}. Подробности в журнале.", "admin", null)]
            : [];
        return Task.FromResult(new JobResult($"Ошибок с момента запуска: {total}", alerts));
    }
}

/// <summary>
/// Organisation-wide analytics refresh for administrators: cash gap forecasts and the number of signals to check.
/// Uses the same read-only services as the analytics API.
/// </summary>
public sealed class AnalyticsRefreshJob : IAutomationJob
{
    public string Name => "analytics-refresh";
    public string Description => "Обновление аналитики и AI-сигналов по всей организации";
    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task<JobResult> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<CashDb>();
        var analytics = services.GetRequiredService<AnalyticsService>();
        var boxes = await db.Cashboxes.AsNoTracking().Where(x => x.Active).Select(x => new { x.Id, x.BranchId }).ToListAsync(ct);
        var scope = new AnalyticsScope(Guid.Empty, boxes.Select(x => x.Id).ToArray(), boxes.Select(x => x.BranchId).Distinct().ToArray(), true, true, ["admin"]);
        var today = BusinessClock.Today;
        var finance = await analytics.FinanceAsync(scope, today.AddDays(-29), today, null, null, ct);
        var alerts = new List<AutomationAlert>();
        foreach (var gap in finance.Insights.Where(x => x.Code == "cash_gap"))
            alerts.Add(new(Name, "cash_gap_forecast", "danger", gap.Title + ". " + gap.Explanation, "admin", null));
        var toCheck = finance.Insights.Count(x => x.Code is "unusual_amount" or "possible_duplicate");
        if (toCheck > 0)
            alerts.Add(new(Name, "operations_to_check", "warning", $"Операций, требующих проверки (необычные суммы и возможные дубликаты за 30 дней): {toCheck}. Откройте раздел аналитики.", "admin", null));
        return new($"Сигналов: {finance.Insights.Count}", alerts);
    }
}
