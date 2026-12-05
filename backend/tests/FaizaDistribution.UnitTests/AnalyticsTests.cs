using FaizaDistribution.Application.Analytics;
using Xunit;

namespace FaizaDistribution.UnitTests;

public class ForecastingTests
{
    private static double[] Weekly(int days, double trend = 0, double noise = 0, int seed = 7)
    {
        var random = new Random(seed);
        double[] profile = [100, 120, 130, 125, 160, 40, 20];
        return Enumerable.Range(0, days).Select(i => profile[i % 7] + trend * i + (random.NextDouble() - 0.5) * 2 * noise).ToArray();
    }

    [Fact]
    public void ShortHistoryIsReportedAsInsufficient()
    {
        var result = Forecasting.Forecast(Weekly(20), 7);
        Assert.False(result.Sufficient);
        Assert.Contains("Недостаточно данных", result.Reason);
        Assert.Empty(result.Values);
    }

    [Fact]
    public void AllZeroHistoryIsInsufficient() =>
        Assert.False(Forecasting.Forecast(new double[60], 7).Sufficient);

    [Fact]
    public void SeasonalSeriesBeatsNaiveAndKeepsTheWeeklyShape()
    {
        var result = Forecasting.Forecast(Weekly(91, trend: 0.5, noise: 5), 7);
        Assert.True(result.Sufficient);
        Assert.Equal(Forecasting.SeasonalNaive, result.Baseline);
        var naive = result.Scores.Single(x => x.Model == Forecasting.Naive).Mae;
        var chosen = result.Scores.Single(x => x.Model == result.Model).Mae;
        Assert.True(chosen < naive);
        // Friday peak and Sunday trough survive in the forecast.
        Assert.True(result.Values.Max() - result.Values.Min() > 80);
    }

    [Fact]
    public void ModelIsUsedOnlyWhenItBeatsTheBaselineOnTheHoldout()
    {
        var result = Forecasting.Forecast(Weekly(120, noise: 40, seed: 3), 14);
        var baseline = result.Scores.Single(x => x.Model == result.Baseline).Mae;
        var chosen = result.Scores.Single(x => x.Model == result.Model).Mae;
        Assert.True(chosen <= baseline);
        Assert.Equal(result.Model != result.Baseline, result.BeatsBaseline);
        Assert.Equal(14, result.Values.Count);
        Assert.All(result.Values, v => Assert.True(v >= 0));
    }

    [Fact]
    public void HoldoutIsAtLeastOneSeasonAndNeverTrainedOn()
    {
        var series = Weekly(40);
        var result = Forecasting.Forecast(series, 3);
        Assert.InRange(result.HoldoutDays, Forecasting.Season, 28);
        Assert.Equal(40, result.HistoryDays);
    }

    [Fact]
    public void DailySeriesFillsMissingDaysWithZero()
    {
        var from = new DateOnly(2026, 11, 1);
        var series = Forecasting.Daily([(from, 10m), (from.AddDays(2), 5m), (from.AddDays(2), 1.5m), (from.AddDays(9), 99m)], from, from.AddDays(3));
        Assert.Equal([10, 0, 6.5, 0], series);
    }

    [Fact]
    public void ScoreComputesMaeAndSmape()
    {
        var score = Forecasting.Score("x", [10, 0, 20], [12, 0, 10]);
        Assert.Equal(4, score.Mae);
        Assert.NotNull(score.Smape);
    }
}

public class FinancialSignalsTests
{
    private static readonly DateOnly Day = new(2026, 11, 2);

    private static OperationPoint Op(long id, decimal amount, int day = 0, string description = "Оплата поставщику", long category = 1, long? party = 5, long cashbox = 1, string type = "expense") =>
        new(id, cashbox, 1, Day.AddDays(day), type, amount, category, "Закупка", party, description, $"РКО-{id}", DateTime.UtcNow);

    [Fact]
    public void RobustScoreFlagsOnlyTheOutlier()
    {
        var ops = Enumerable.Range(1, 20).Select(i => Op(i, 1000 + i * 10, i)).Append(Op(99, 25000, 25)).ToArray();
        var hits = FinancialSignals.Anomalies(ops);
        Assert.Single(hits);
        Assert.Equal(99, hits[0].Operation.Id);
        Assert.True(hits[0].RobustZ > FinancialSignals.AnomalyThreshold);
    }

    [Fact]
    public void SmallGroupsAreNotScored() =>
        Assert.Empty(FinancialSignals.Anomalies(Enumerable.Range(1, 5).Select(i => Op(i, i == 5 ? 99999 : 100, i))));

    [Fact]
    public void DuplicateNeedsSameAmountPartyAndCloseDates()
    {
        var ops = new[]
        {
            Op(1, 500, 0, "Оплата за аренду, ноябрь"), Op(2, 500, 1, "оплата за аренду ноябрь"),
            Op(3, 500, 10, "Оплата за аренду, ноябрь"),
            Op(4, 501, 0, "Оплата за аренду, ноябрь"),
            Op(5, 500, 0, "Оплата за аренду, ноябрь", party: 6),
            Op(6, 500, 0, "Оплата за аренду, ноябрь", cashbox: 2),
        };
        var pair = Assert.Single(FinancialSignals.Duplicates(ops));
        Assert.Equal((1, 2), (pair.First.Id, pair.Second.Id));
        Assert.Equal(1.0, pair.DescriptionSimilarity);
    }

    [Fact]
    public void DifferentPurposeIsNotADuplicate() =>
        Assert.Empty(FinancialSignals.Duplicates([Op(1, 500, 0, "Аренда склада"), Op(2, 500, 0, "Ремонт кондиционера в офисе")]));

    [Fact]
    public void GapIsTheFirstDayBelowThreshold()
    {
        // 100 → 60 → −10 → −10 → 0: the gap opens on the second forecast day.
        var gap = FinancialSignals.ProjectGap(100m, Day, [10, 10, 10, 10], [50, 80, 10, 0]);
        Assert.Equal(Day.AddDays(2), gap.FirstGapDate);
        Assert.Equal(-10m, gap.LowestBalance);
        Assert.Equal(Day.AddDays(2), gap.LowestDate);
    }

    [Fact]
    public void NoGapWhenBalanceStaysPositive() =>
        Assert.Null(FinancialSignals.ProjectGap(100m, Day, [10, 10], [5, 5]).FirstGapDate);

    [Fact]
    public void AgingBucketsByDaysPastDue()
    {
        var buckets = FinancialSignals.Aging([(Day, 10m), (Day.AddDays(-1), 20m), (Day.AddDays(-45), 30m), (Day.AddDays(-200), 40m), (Day.AddDays(-5), 0m)], Day);
        Assert.Equal(["current", "1-30", "31-60", "61-90", "90+"], buckets.Select(x => x.Bucket));
        Assert.Equal([10m, 20m, 30m, 0m, 40m], buckets.Select(x => x.Amount));
    }

    [Fact]
    public void BranchDeviationNeedsThreeBranches()
    {
        Assert.Empty(FinancialSignals.BranchDeviations(new Dictionary<long, decimal> { [1] = 1, [2] = 100 }));
        var flagged = FinancialSignals.BranchDeviations(new Dictionary<long, decimal> { [1] = 100, [2] = 105, [3] = 98, [4] = 102, [5] = 400 });
        Assert.Equal(5, Assert.Single(flagged).BranchId);
    }

    [Fact]
    public void OverspendComparesWithPreviousPeriods()
    {
        var result = FinancialSignals.Overspending([(1, "Топливо", 2000m, [1000m, 1100m, 950m, 1050m]), (2, "Связь", 1100m, [1000m, 1100m, 950m, 1050m]), (3, "Новая", 5000m, [0m, 0m, 100m])]);
        var hit = Assert.Single(result);
        Assert.Equal(1, hit.CategoryId);
        Assert.True(hit.ChangePercent > 80);
    }

    [Fact]
    public void MedianOfEvenCount() => Assert.Equal(2.5m, FinancialSignals.Median([1m, 2m, 3m, 4m]));
}

public class DistributionSignalsTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    [Fact]
    public void StockoutLevelUsesLeadTimeAndMinimum()
    {
        Assert.Equal("high", DistributionSignals.Stockout(new(1, "Молоко", 1, 1, 30, 0, 7), 10).Level);
        Assert.Equal("medium", DistributionSignals.Stockout(new(1, "Молоко", 1, 1, 100, 0, 7), 10).Level);
        Assert.Equal("low", DistributionSignals.Stockout(new(1, "Молоко", 1, 1, 500, 0, 7), 10).Level);
        Assert.Equal("high", DistributionSignals.Stockout(new(1, "Молоко", 1, 1, 500, 600, 7), 1).Level);
        Assert.Null(DistributionSignals.Stockout(new(1, "Молоко", 1, 1, 500, 0, 7), 0).DaysOfCover);
    }

    [Fact]
    public void ExpiryRiskFollowsFifo()
    {
        LotPoint[] lots = [new(1, "Йогурт", 1, 1, 10, Today.AddDays(5), 100), new(1, "Йогурт", 1, 1, 11, Today.AddDays(10), 100)];
        var risks = DistributionSignals.Expiry(lots, new Dictionary<long, double> { [1] = 12 }, Today);
        // 5 days × 12 = 60 of the first lot sold, 40 expire; second lot gets 10×12 − 60 = 60, 40 expire.
        Assert.Equal([40m, 40m], risks.Select(x => x.AtRisk));
    }

    [Fact]
    public void NoDemandMeansWholeLotIsAtRisk() =>
        Assert.Equal(50m, Assert.Single(DistributionSignals.Expiry([new(2, "Сыр", 1, 1, 1, Today.AddDays(3), 50)], new Dictionary<long, double>(), Today)).AtRisk);

    [Fact]
    public void TurnoverAndDaysOnHand()
    {
        var t = DistributionSignals.TurnoverOf(1, 300, 100, 30);
        Assert.Equal(3, t.TurnoverRatio);
        Assert.Equal(10, t.DaysOnHand);
        Assert.Null(DistributionSignals.TurnoverOf(1, 0, 100, 30).TurnoverRatio);
    }
}

public class AssistantAnswerGuardTests
{
    [Fact]
    public void RejectsInventedShortNumbers()
    {
        const string facts = "[{\"value\":\"5\"}]";
        Assert.True(AssistantGuard.IsSafeAnswer("5", facts));
        Assert.False(AssistantGuard.IsSafeAnswer("9", facts));
        Assert.False(AssistantGuard.IsSafeAnswer("42", facts));
    }
}
