namespace FaizaDistribution.Application;

/// <summary>Начальный остаток кассы, введённый внутри периода.</summary>
public sealed record BalanceActivation(long CashboxId, DateOnly Date, decimal Amount);
public sealed record DailyBalance(DateOnly Date, decimal Balance);

/// <summary>
/// Движение за период. Opening включает начальный остаток, введённый не позже первого дня,
/// Activations — введённые позже. Closing всегда равен остатку на последний день.
/// </summary>
public sealed record PeriodBalance(decimal Opening, IReadOnlyList<BalanceActivation> Activations, decimal Income, decimal Expense)
{
    public decimal Activation => Activations.Sum(x => x.Amount);
    public decimal Closing => Opening + Activation + Income - Expense;
}

/// <summary>Единственный источник денежных остатков для API, отчётов и выгрузок.</summary>
public interface IBalanceService
{
    Task<decimal> AtAsync(long cashboxId, DateOnly date, CancellationToken ct = default);
    Task<IReadOnlyDictionary<long, decimal>> AtAsync(IReadOnlyCollection<long> cashboxIds, DateOnly date, CancellationToken ct = default);
    /// <summary>Остаток на начало дня: с этой суммой открывается смена.</summary>
    Task<decimal> StartOfDayAsync(long cashboxId, DateOnly date, CancellationToken ct = default);
    Task<PeriodBalance> PeriodAsync(IReadOnlyCollection<long> cashboxIds, DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<IReadOnlyList<DailyBalance>> TrendAsync(IReadOnlyCollection<long> cashboxIds, DateOnly from, DateOnly to, CancellationToken ct = default);
}
