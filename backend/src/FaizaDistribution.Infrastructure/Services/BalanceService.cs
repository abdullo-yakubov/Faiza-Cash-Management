using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

public sealed class BalanceService(CashDb db) : IBalanceService
{
    public async Task<decimal> AtAsync(long cashboxId, DateOnly date, CancellationToken ct = default)
    {
        if (!await db.Cashboxes.AnyAsync(x => x.Id == cashboxId, ct)) throw new KeyNotFoundException("Касса не найдена.");
        return (await AtAsync([cashboxId], date, ct))[cashboxId];
    }

    public async Task<IReadOnlyDictionary<long, decimal>> AtAsync(IReadOnlyCollection<long> cashboxIds, DateOnly date, CancellationToken ct = default)
    {
        var ids = cashboxIds.Distinct().ToArray();
        var openings = await db.Openings.AsNoTracking().Where(x => ids.Contains(x.CashboxId) && x.Date <= date)
            .ToDictionaryAsync(x => x.CashboxId, x => x.Amount, ct);
        var moves = await Posted(ids).Where(x => x.Date <= date).GroupBy(x => x.CashboxId)
            .Select(g => new { g.Key, Delta = g.Sum(x => x.Type == "income" ? x.Amount : -x.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Delta, ct);
        return ids.ToDictionary(id => id, id => openings.GetValueOrDefault(id) + moves.GetValueOrDefault(id));
    }

    public async Task<decimal> StartOfDayAsync(long cashboxId, DateOnly date, CancellationToken ct = default) =>
        (await PeriodAsync([cashboxId], date, date, ct)).Opening;

    public async Task<PeriodBalance> PeriodAsync(IReadOnlyCollection<long> cashboxIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var ids = cashboxIds.Distinct().ToArray();
        var openings = await db.Openings.AsNoTracking().Where(x => ids.Contains(x.CashboxId) && x.Date <= to)
            .OrderBy(x => x.Date).ThenBy(x => x.CashboxId)
            .Select(x => new BalanceActivation(x.CashboxId, x.Date, x.Amount)).ToListAsync(ct);
        var moves = await Posted(ids).Where(x => x.Date <= to).GroupBy(_ => 1).Select(g => new
        {
            Before = g.Sum(x => x.Date < from ? (x.Type == "income" ? x.Amount : -x.Amount) : 0m),
            Income = g.Sum(x => x.Date >= from && x.Type == "income" ? x.Amount : 0m),
            Expense = g.Sum(x => x.Date >= from && x.Type == "expense" ? x.Amount : 0m)
        }).SingleOrDefaultAsync(ct);
        return new(openings.Where(x => x.Date <= from).Sum(x => x.Amount) + (moves?.Before ?? 0m),
            openings.Where(x => x.Date > from).ToList(), moves?.Income ?? 0m, moves?.Expense ?? 0m);
    }

    public async Task<IReadOnlyList<DailyBalance>> TrendAsync(IReadOnlyCollection<long> cashboxIds, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var ids = cashboxIds.Distinct().ToArray();
        var period = await PeriodAsync(ids, from, to, ct);
        var activations = period.Activations.GroupBy(x => x.Date).ToDictionary(x => x.Key, x => x.Sum(y => y.Amount));
        var moves = await Posted(ids).Where(x => x.Date >= from && x.Date <= to).GroupBy(x => x.Date)
            .Select(g => new { g.Key, Delta = g.Sum(x => x.Type == "income" ? x.Amount : -x.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Delta, ct);
        var balance = period.Opening;
        var result = new List<DailyBalance>(to.DayNumber - from.DayNumber + 1);
        for (var day = from.DayNumber; day <= to.DayNumber; day++)
        {
            var date = DateOnly.FromDayNumber(day);
            balance += activations.GetValueOrDefault(date) + moves.GetValueOrDefault(date);
            result.Add(new(date, balance));
        }
        return result;
    }

    private IQueryable<CashOperation> Posted(long[] ids) =>
        db.Operations.AsNoTracking().Where(x => ids.Contains(x.CashboxId) && x.Status == "posted");
}
