using FaizaDistribution.Application;
using Xunit;

namespace FaizaDistribution.UnitTests;

// Прогноз разрывов и сценарии M14: коэффициенты меняют только плановые движения, остаток считается по дням.
public class ForecastRulesTests
{
    static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void Build_carries_overdue_items_to_the_first_day_and_flags_the_gap()
    {
        var plan = ForecastRules.Build(100m, Today, 3,
        [
            new ForecastItem(Today.AddDays(-2), 0m, 30m, "planned"),
            new ForecastItem(Today.AddDays(1), 0m, 90m, "settlement"),
            new ForecastItem(Today.AddDays(2), 50m, 0m, "planned"),
        ]);
        Assert.Equal([70m, -20m, 30m], plan.Select(d => d.Balance));
        Assert.Equal([false, true, false], plan.Select(d => d.Gap));
    }

    [Fact]
    public void Scale_applies_factors_separately_and_rounds_half_away_from_zero()
    {
        var items = ForecastRules.Scale([new ForecastItem(Today, 10.05m, 0m, "planned"), new ForecastItem(Today, 0m, 0.25m, "planned")], 0.5m, 1.1m);
        Assert.Equal(5.03m, items[0].Inflow);   // 5.025 → 5.03
        Assert.Equal(0.28m, items[1].Outflow);  // 0.275 → 0.28
        Assert.Equal(0m, items[0].Outflow);
    }

    [Fact]
    public void Base_scenario_matches_the_plain_forecast()
    {
        ForecastItem[] items = [new(Today, 120.10m, 0m, "planned"), new(Today.AddDays(1), 0m, 75.55m, "settlement")];
        var plain = ForecastRules.Build(10m, Today, 5, items);
        var scaled = ForecastRules.Build(10m, Today, 5, ForecastRules.Scale(items, 1m, 1m));
        Assert.Equal(plain.Select(d => d.Balance), scaled.Select(d => d.Balance));
    }

    [Fact]
    public void Pessimistic_scenario_can_reveal_a_gap_the_base_scenario_does_not()
    {
        ForecastItem[] items = [new(Today, 100m, 0m, "planned"), new(Today.AddDays(1), 0m, 105m, "planned")];
        var baseline = ForecastRules.Build(10m, Today, 2, ForecastRules.Scale(items, 1m, 1m));
        var pessimistic = ForecastRules.Build(10m, Today, 2, ForecastRules.Scale(items, 0.85m, 1.10m));
        Assert.DoesNotContain(baseline, d => d.Gap);
        Assert.Equal(-20.50m, pessimistic[^1].Balance); // 10 + 85 − 115.50
        Assert.True(pessimistic[^1].Gap);
    }

    [Fact]
    public void Scale_rejects_negative_factors()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ForecastRules.Scale([], -0.1m, 1m));
    }
}
