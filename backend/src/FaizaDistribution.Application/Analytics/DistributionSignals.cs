namespace FaizaDistribution.Application.Analytics;

/// <summary>Stock of one product in one warehouse (base units).</summary>
public sealed record StockPoint(long ProductId, string Product, long WarehouseId, long BranchId, decimal Available, decimal MinStock, int? LeadTimeDays);
public sealed record LotPoint(long ProductId, string Product, long WarehouseId, long BranchId, long LotId, DateOnly ExpiryDate, decimal Quantity);
public sealed record ShipmentPoint(long ProductId, long WarehouseId, long BranchId, DateOnly Date, decimal Quantity, decimal Amount);

public sealed record StockoutRisk(StockPoint Stock, double DailyDemand, double? DaysOfCover, string Level);
public sealed record ExpiryRisk(LotPoint Lot, int DaysToExpiry, double ExpectedSold, decimal AtRisk);
public sealed record Turnover(long ProductId, decimal Shipped, decimal AverageStock, double? TurnoverRatio, double? DaysOnHand);

/// <summary>Inventory rules on top of the demand forecast. Deterministic formulas, not machine learning.</summary>
public static class DistributionSignals
{
    public const int DefaultLeadTimeDays = 7;

    /// <summary>
    /// Days of cover = available / forecast daily demand. High: cover shorter than lead time or stock below minimum;
    /// medium: shorter than twice the lead time.
    /// </summary>
    public static StockoutRisk Stockout(StockPoint stock, double dailyDemand)
    {
        var lead = stock.LeadTimeDays ?? DefaultLeadTimeDays;
        double? cover = dailyDemand > 0 ? Math.Round((double)stock.Available / dailyDemand, 1) : null;
        var level = stock.Available <= 0 && dailyDemand > 0 ? "high"
            : stock.MinStock > 0 && stock.Available < stock.MinStock ? "high"
            : cover is { } c && c < lead ? "high"
            : cover is { } d && d < 2 * lead ? "medium"
            : "low";
        return new(stock, Math.Round(dailyDemand, 3), cover, level);
    }

    /// <summary>
    /// FIFO by expiry date: lots that expire first are sold first at the forecast daily demand.
    /// The quantity of a lot that demand cannot absorb before its expiry date is at risk.
    /// </summary>
    public static IReadOnlyList<ExpiryRisk> Expiry(IEnumerable<LotPoint> lots, IReadOnlyDictionary<long, double> dailyDemand, DateOnly today, int horizonDays = 60)
    {
        var result = new List<ExpiryRisk>();
        foreach (var product in lots.Where(x => x.Quantity > 0).GroupBy(x => (x.ProductId, x.WarehouseId)))
        {
            var demand = dailyDemand.TryGetValue(product.Key.ProductId, out var d) ? Math.Max(0, d) : 0;
            double consumedBefore = 0;
            foreach (var lot in product.OrderBy(x => x.ExpiryDate))
            {
                var days = lot.ExpiryDate.DayNumber - today.DayNumber;
                var capacity = Math.Max(0, demand * Math.Max(0, days) - consumedBefore);
                var sold = Math.Min((double)lot.Quantity, capacity);
                consumedBefore += sold;
                var atRisk = Math.Round(lot.Quantity - (decimal)sold, 3);
                if (days <= horizonDays && atRisk > 0) result.Add(new(lot, days, Math.Round(sold, 3), atRisk));
            }
        }
        return result.OrderBy(x => x.DaysToExpiry).ToList();
    }

    /// <summary>Turnover = shipped quantity / average stock for the period; days on hand = period days / turnover.</summary>
    public static Turnover TurnoverOf(long productId, decimal shipped, decimal averageStock, int periodDays)
    {
        if (averageStock <= 0 || shipped <= 0) return new(productId, shipped, averageStock, null, null);
        var ratio = (double)(shipped / averageStock);
        return new(productId, shipped, averageStock, Math.Round(ratio, 2), Math.Round(periodDays / ratio, 1));
    }
}
