namespace FaizaDistribution.Application.Analytics;

/// <summary>One posted document as the analytics sees it (read model, no tracking).</summary>
public sealed record OperationPoint(long Id, long CashboxId, long BranchId, DateOnly Date, string Type, decimal Amount, long CategoryId, string Category, long? CounterpartyId, string Description, string? DocumentNumber, DateTime CreatedAt);

public sealed record AnomalyHit(OperationPoint Operation, decimal GroupMedian, decimal GroupMad, double RobustZ, int GroupSize);
public sealed record DuplicatePair(OperationPoint First, OperationPoint Second, int DaysApart, double DescriptionSimilarity);
public sealed record CashGap(bool Sufficient, string? Reason, DateOnly? FirstGapDate, decimal LowestBalance, DateOnly? LowestDate, IReadOnlyList<(DateOnly Date, decimal Balance)> Path);
public sealed record AgingBucket(string Bucket, int Count, decimal Amount);
public sealed record BranchDeviation(long BranchId, decimal Value, decimal PeerMedian, double RobustZ);
public sealed record Overspend(long CategoryId, string Category, decimal Current, decimal PriorMean, decimal PriorStdDev, int PriorPeriods, decimal ChangePercent);

/// <summary>
/// Statistical signals for financial control. A signal is a reason to look, not evidence of fraud.
/// </summary>
public static class FinancialSignals
{
    /// <summary>Iglewicz–Hoaglin modified z-score threshold.</summary>
    public const double AnomalyThreshold = 3.5;
    public const int MinimumGroupSize = 10;

    /// <summary>
    /// Unusual amounts within one (type, category) group: modified z = 0.6745·(x − median)/MAD.
    /// Median and MAD are robust: a few large payments do not hide each other as they would with mean and standard deviation.
    /// </summary>
    public static IReadOnlyList<AnomalyHit> Anomalies(IEnumerable<OperationPoint> operations)
    {
        var hits = new List<AnomalyHit>();
        foreach (var group in operations.GroupBy(x => (x.Type, x.CategoryId)))
        {
            var items = group.ToArray();
            if (items.Length < MinimumGroupSize) continue;
            var median = Median(items.Select(x => x.Amount));
            var mad = Median(items.Select(x => Math.Abs(x.Amount - median)));
            if (mad == 0) continue;
            foreach (var item in items)
            {
                var z = RobustZ(item.Amount, median, mad);
                if (z > AnomalyThreshold) hits.Add(new(item, median, mad, Math.Round(z, 2), items.Length));
            }
        }
        return hits.OrderByDescending(x => x.RobustZ).ToList();
    }

    /// <summary>
    /// Possible duplicates: same cashbox, type, amount and counterparty (or category when there is none),
    /// dates at most <paramref name="maxDays"/> apart and similar descriptions.
    /// Different document numbers do not exclude a duplicate: a payment entered twice gets two numbers.
    /// </summary>
    public static IReadOnlyList<DuplicatePair> Duplicates(IEnumerable<OperationPoint> operations, int maxDays = 2, double minSimilarity = 0.6)
    {
        var pairs = new List<DuplicatePair>();
        foreach (var group in operations.GroupBy(x => (x.CashboxId, x.Type, x.Amount, Party: x.CounterpartyId ?? -x.CategoryId)))
        {
            var items = group.OrderBy(x => x.Date).ThenBy(x => x.Id).ToArray();
            for (var i = 0; i < items.Length; i++)
            for (var j = i + 1; j < items.Length && items[j].Date.DayNumber - items[i].Date.DayNumber <= maxDays; j++)
            {
                var similarity = Similarity(items[i].Description, items[j].Description);
                if (similarity >= minSimilarity)
                    pairs.Add(new(items[i], items[j], items[j].Date.DayNumber - items[i].Date.DayNumber, Math.Round(similarity, 2)));
            }
        }
        return pairs;
    }

    /// <summary>Token Jaccard similarity of two descriptions, case- and punctuation-insensitive. Two empty descriptions are identical.</summary>
    public static double Similarity(string? a, string? b)
    {
        var x = Tokens(a); var y = Tokens(b);
        if (x.Count == 0 && y.Count == 0) return 1;
        var union = x.Union(y).Count();
        return union == 0 ? 0 : (double)x.Intersect(y).Count() / union;
    }

    private static HashSet<string> Tokens(string? text) =>
        (text ?? "").ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries).ToHashSet();

    private static readonly char[] Separators = [' ', ',', '.', ';', ':', '-', '—', '«', '»', '"', '(', ')', '/', '\t', '\n', '№'];

    /// <summary>Projects the balance with forecast daily net flow and finds the first day it would drop below <paramref name="threshold"/>.</summary>
    public static CashGap ProjectGap(decimal currentBalance, DateOnly today, IReadOnlyList<double> forecastIncome, IReadOnlyList<double> forecastExpense, decimal threshold = 0)
    {
        if (forecastIncome.Count == 0 || forecastExpense.Count == 0)
            return new(false, "Недостаточно данных для прогноза движения денег.", null, currentBalance, null, []);
        var balance = currentBalance;
        var path = new List<(DateOnly, decimal)>();
        DateOnly? gap = null, lowestDate = null; var lowest = currentBalance;
        for (var i = 0; i < Math.Min(forecastIncome.Count, forecastExpense.Count); i++)
        {
            balance += Math.Round((decimal)(forecastIncome[i] - forecastExpense[i]), 2);
            var date = today.AddDays(i + 1);
            path.Add((date, balance));
            if (balance < lowest) { lowest = balance; lowestDate = date; }
            if (gap is null && balance < threshold) gap = date;
        }
        return new(true, null, gap, lowest, lowestDate, path);
    }

    /// <summary>Overdue buckets by days past due on <paramref name="today"/>.</summary>
    public static IReadOnlyList<AgingBucket> Aging(IEnumerable<(DateOnly DueDate, decimal Outstanding)> debts, DateOnly today)
    {
        string Bucket(int days) => days <= 0 ? "current" : days <= 30 ? "1-30" : days <= 60 ? "31-60" : days <= 90 ? "61-90" : "90+";
        string[] order = ["current", "1-30", "31-60", "61-90", "90+"];
        var grouped = debts.Where(x => x.Outstanding > 0).GroupBy(x => Bucket(today.DayNumber - x.DueDate.DayNumber)).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(x => x.Outstanding)));
        return order.Select(b => grouped.TryGetValue(b, out var v) ? new AgingBucket(b, v.Item1, v.Item2) : new AgingBucket(b, 0, 0)).ToList();
    }

    /// <summary>Branches whose value differs from the peer median by more than the modified z threshold. Needs at least three branches.</summary>
    public static IReadOnlyList<BranchDeviation> BranchDeviations(IReadOnlyDictionary<long, decimal> valueByBranch, double threshold = AnomalyThreshold)
    {
        if (valueByBranch.Count < 3) return [];
        var median = Median(valueByBranch.Values);
        var mad = Median(valueByBranch.Values.Select(x => Math.Abs(x - median)));
        if (mad == 0) return [];
        return valueByBranch.Select(kv => new BranchDeviation(kv.Key, kv.Value, median, Math.Round(0.6745 * (double)(kv.Value - median) / (double)mad, 2)))
            .Where(x => Math.Abs(x.RobustZ) > threshold).OrderByDescending(x => Math.Abs(x.RobustZ)).ToList();
    }

    /// <summary>
    /// Category expense in the current period compared with the previous periods of equal length:
    /// flagged when above mean + 2σ and at least 20% higher. Needs three previous periods with spending.
    /// </summary>
    public static IReadOnlyList<Overspend> Overspending(IEnumerable<(long CategoryId, string Category, decimal Current, decimal[] Prior)> categories)
    {
        var result = new List<Overspend>();
        foreach (var (id, name, current, prior) in categories)
        {
            var spent = prior.Where(x => x > 0).ToArray();
            if (spent.Length < 3) continue;
            var mean = prior.Average();
            var sd = (decimal)Math.Sqrt(prior.Select(x => Math.Pow((double)(x - mean), 2)).Sum() / (prior.Length - 1));
            if (mean > 0 && current > mean + 2 * sd && current >= mean * 1.2m)
                result.Add(new(id, name, current, Math.Round(mean, 2), Math.Round(sd, 2), prior.Length, Math.Round((current - mean) / mean * 100, 1)));
        }
        return result.OrderByDescending(x => x.ChangePercent).ToList();
    }

    /// <summary>Iglewicz–Hoaglin modified z-score: 0.6745·(x − median)/MAD.</summary>
    public static double RobustZ(decimal value, decimal median, decimal mad) => 0.6745 * (double)(value - median) / (double)mad;

    public static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.OrderBy(x => x).ToArray();
        if (sorted.Length == 0) return 0;
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
