namespace FaizaDistribution.Application.Analytics;

/// <summary>Accuracy of one model on the held-out tail of the series.</summary>
public sealed record ModelScore(string Model, double Mae, double? Smape);

/// <summary>
/// Forecast with the evidence behind it: which models were compared on the held-out tail,
/// which one won and whether it beat the simple baseline. Values are daily amounts.
/// </summary>
public sealed record ForecastResult(
    bool Sufficient,
    string? Reason,
    string Model,
    string Baseline,
    bool BeatsBaseline,
    int HistoryDays,
    int HoldoutDays,
    IReadOnlyList<ModelScore> Scores,
    IReadOnlyList<double> Values);

/// <summary>
/// Statistical time series forecasting (not machine learning): naive, seasonal naive (week),
/// 7-day moving average, Holt linear trend and additive Holt-Winters with a weekly season.
/// Every forecast is validated on a held-out tail; a model is used only when it beats the baseline.
/// </summary>
public static class Forecasting
{
    public const int Season = 7;
    public const int MinimumHistory = 28;
    public const string Naive = "naive";
    public const string SeasonalNaive = "seasonal_naive_7";
    public const string MovingAverage = "moving_average_7";
    public const string Holt = "holt_linear";
    public const string HoltWinters = "holt_winters_additive_7";

    private static readonly double[] Grid = [0.05, 0.2, 0.4, 0.6, 0.8];

    public static ForecastResult Forecast(IReadOnlyList<double> history, int horizon)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        if (history.Count < MinimumHistory)
            return new(false, $"Недостаточно данных: нужно не менее {MinimumHistory} дней истории, есть {history.Count}.", Naive, Naive, false, history.Count, 0, [], []);
        if (history.All(x => x == 0))
            return new(false, "Недостаточно данных: за период нет ни одной операции.", Naive, Naive, false, history.Count, 0, [], []);

        var holdout = Math.Clamp(history.Count / 4, Season, 28);
        var train = history.Take(history.Count - holdout).ToArray();
        var test = history.Skip(history.Count - holdout).ToArray();
        var models = Candidates(train.Length);
        var scores = models.Select(m => Score(m, Predict(m, train, holdout), test)).ToList();
        var baseline = train.Length >= 2 * Season ? SeasonalNaive : Naive;
        var baselineMae = scores.Single(x => x.Model == baseline).Mae;
        var best = scores.OrderBy(x => x.Mae).ThenBy(x => x.Model == baseline ? 0 : 1).First();
        // A model is used only when it is strictly better than the baseline on unseen data.
        var chosen = best.Mae < baselineMae ? best.Model : baseline;
        var values = Predict(chosen, history.ToArray(), horizon).Select(x => Math.Max(0, x)).ToArray();
        return new(true, null, chosen, baseline, chosen != baseline, history.Count, holdout, scores, values);
    }

    private static string[] Candidates(int length) =>
        length >= 2 * Season ? [Naive, SeasonalNaive, MovingAverage, Holt, HoltWinters] : [Naive, MovingAverage, Holt];

    public static double[] Predict(string model, double[] series, int horizon) => model switch
    {
        Naive => Enumerable.Repeat(series[^1], horizon).ToArray(),
        SeasonalNaive => Enumerable.Range(0, horizon).Select(h => series[series.Length - Season + h % Season]).ToArray(),
        MovingAverage => Enumerable.Repeat(series.TakeLast(Season).Average(), horizon).ToArray(),
        Holt => FitHolt(series, horizon),
        HoltWinters => FitHoltWinters(series, horizon),
        _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
    };

    public static ModelScore Score(string model, IReadOnlyList<double> forecast, IReadOnlyList<double> actual)
    {
        var mae = forecast.Zip(actual, (f, a) => Math.Abs(f - a)).Average();
        var terms = forecast.Zip(actual, (f, a) => (f, a)).Where(x => Math.Abs(x.f) + Math.Abs(x.a) > 0).Select(x => 2 * Math.Abs(x.f - x.a) / (Math.Abs(x.f) + Math.Abs(x.a))).ToArray();
        return new(model, Math.Round(mae, 2), terms.Length == 0 ? null : Math.Round(terms.Average() * 100, 1));
    }

    private static double[] FitHolt(double[] y, int horizon)
    {
        (double sse, double level, double trend) best = (double.MaxValue, 0, 0);
        foreach (var alpha in Grid)
        foreach (var beta in Grid)
        {
            double level = y[0], trend = y.Length > 1 ? y[1] - y[0] : 0, sse = 0;
            for (var t = 1; t < y.Length; t++)
            {
                var error = y[t] - (level + trend);
                sse += error * error;
                var previous = level;
                level = alpha * y[t] + (1 - alpha) * (level + trend);
                trend = beta * (level - previous) + (1 - beta) * trend;
            }
            if (sse < best.sse) best = (sse, level, trend);
        }
        return Enumerable.Range(1, horizon).Select(h => best.level + h * best.trend).ToArray();
    }

    private static double[] FitHoltWinters(double[] y, int horizon)
    {
        const int m = Season;
        (double sse, double level, double trend, double[] seasonal, int length) best = (double.MaxValue, 0, 0, [], 0);
        var firstMean = y.Take(m).Average();
        var secondMean = y.Skip(m).Take(m).Average();
        foreach (var alpha in Grid)
        foreach (var beta in Grid)
        foreach (var gamma in Grid)
        {
            double level = firstMean, trend = (secondMean - firstMean) / m, sse = 0;
            var seasonal = y.Take(m).Select(x => x - firstMean).ToArray();
            for (var t = m; t < y.Length; t++)
            {
                var s = seasonal[t % m];
                var error = y[t] - (level + trend + s);
                sse += error * error;
                var previous = level;
                level = alpha * (y[t] - s) + (1 - alpha) * (level + trend);
                trend = beta * (level - previous) + (1 - beta) * trend;
                seasonal[t % m] = gamma * (y[t] - level) + (1 - gamma) * s;
            }
            if (sse < best.sse) best = (sse, level, trend, seasonal, y.Length);
        }
        return Enumerable.Range(1, horizon).Select(h => best.level + h * best.trend + best.seasonal[(best.length + h - 1) % m]).ToArray();
    }

    /// <summary>Daily series from sparse (date, amount) points: missing days are zero.</summary>
    public static double[] Daily(IEnumerable<(DateOnly Date, decimal Amount)> points, DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        if (days <= 0) return [];
        var series = new double[days];
        foreach (var (date, amount) in points)
            if (date >= from && date <= to) series[date.DayNumber - from.DayNumber] += (double)amount;
        return series;
    }
}
