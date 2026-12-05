namespace FaizaDistribution.Application;

/// <summary>Плановое или ожидаемое движение денег для прогноза.</summary>
public sealed record ForecastItem(DateOnly Date, decimal Inflow, decimal Outflow, string Source);

/// <summary>День прогноза. Balance — прогнозный остаток, а не фактический.</summary>
public sealed record ForecastDay(DateOnly Date, decimal Inflow, decimal Outflow, decimal Balance, bool Gap);

/// <summary>
/// Прогноз кассовых разрывов: фактический остаток на сегодня + плановые и ожидаемые движения.
/// Просроченные ожидания (дата раньше начала) переносятся на первый день прогноза.
/// Разрыв — день, когда прогнозный остаток меньше нуля.
/// </summary>
public static class ForecastRules
{
    public static IReadOnlyList<ForecastDay> Build(decimal actualBalance, DateOnly from, int days, IEnumerable<ForecastItem> items)
    {
        days = Math.Clamp(days, 1, 366);
        var to = from.AddDays(days - 1);
        var byDay = items.Where(x => x.Date <= to).GroupBy(x => x.Date < from ? from : x.Date)
            .ToDictionary(g => g.Key, g => (In: g.Sum(x => x.Inflow), Out: g.Sum(x => x.Outflow)));
        var balance = actualBalance;
        var result = new List<ForecastDay>(days);
        for (var d = 0; d < days; d++)
        {
            var date = from.AddDays(d);
            var (inflow, outflow) = byDay.GetValueOrDefault(date);
            balance += inflow - outflow;
            result.Add(new ForecastDay(date, inflow, outflow, balance, balance < 0));
        }
        return result;
    }

    /// <summary>
    /// Сценарий (M14): поступления умножаются на inflowFactor, расходы — на outflowFactor; каждая сумма округляется
    /// до копеек по MidpointRounding.AwayFromZero. Фактический остаток коэффициентами не изменяется.
    /// </summary>
    public static IReadOnlyList<ForecastItem> Scale(IEnumerable<ForecastItem> items, decimal inflowFactor, decimal outflowFactor)
    {
        if (inflowFactor < 0 || outflowFactor < 0) throw new ArgumentOutOfRangeException(nameof(inflowFactor), "Коэффициент не может быть отрицательным.");
        return items.Select(x => x with
        {
            Inflow = Math.Round(x.Inflow * inflowFactor, 2, MidpointRounding.AwayFromZero),
            Outflow = Math.Round(x.Outflow * outflowFactor, 2, MidpointRounding.AwayFromZero),
        }).ToList();
    }
}
