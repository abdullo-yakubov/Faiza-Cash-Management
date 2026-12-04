using FaizaDistribution.Application;
using Xunit;

public class SettlementRulesTests
{
    [Theory]
    [InlineData(100, 0, "open")]
    [InlineData(100, 0.01, "partially_paid")]
    [InlineData(100, 99.99, "partially_paid")]
    [InlineData(100, 100, "paid")]
    public void Status_follows_paid_amount(decimal total, decimal paid, string expected) =>
        Assert.Equal(expected, SettlementRules.StatusFor(total, paid));
}
