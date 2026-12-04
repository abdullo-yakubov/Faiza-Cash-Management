using FaizaDistribution.Infrastructure.Services;
using Xunit;

namespace FaizaDistribution.UnitTests;

public sealed class BackupControlsTests
{
    private static BackupControls Sample(decimal tjs = 100.10m, decimal? stock = 5m) =>
        new(10, 9, 50, new Dictionary<string, decimal> { ["TJS"] = tjs }, 300m, stock, 2);

    [Fact]
    public void EqualTotalsHaveNoDifferencesEvenWithDifferentDecimalScale()
    {
        Assert.Empty(BackupControls.Compare(Sample(100.10m), Sample(100.1m)));
    }

    [Fact]
    public void ChangedMoneyOrStockIsReported()
    {
        var differences = BackupControls.Compare(Sample(), Sample(tjs: 100.11m, stock: 4m));
        Assert.Contains(differences, x => x.StartsWith("Cash TJS"));
        Assert.Contains(differences, x => x.StartsWith("StockOnHand"));
    }

    [Fact]
    public void MissingCurrencyIsReported()
    {
        var restored = Sample() with { CashByCurrency = new Dictionary<string, decimal>() };
        Assert.Contains(BackupControls.Compare(Sample(), restored), x => x.StartsWith("Cash TJS"));
    }

    [Fact]
    public void ManifestFormatsOneAndTwoAreAcceptedOthersRejected()
    {
        var v1 = new BackupManifest(1, "cash-a", DateTime.UtcNow, 10, "ab", ["m1"]);
        BackupService.ValidateManifest(v1, "cash-a", 10, "AB");
        BackupService.ValidateManifest(v1 with { FormatVersion = 2, Controls = Sample() }, "cash-a", 10, "ab");
        Assert.Throws<InvalidDataException>(() => BackupService.ValidateManifest(v1 with { FormatVersion = 3 }, "cash-a", 10, "ab"));
        Assert.Throws<InvalidDataException>(() => BackupService.ValidateManifest(v1, "cash-a", 11, "ab"));
    }
}
