namespace FaizaDistribution.Application.Analytics;

/// <summary>
/// Read-only inventory and sales data for analytics. Implemented by the distribution module (AGENT 03);
/// until it is registered the analytics reports "Недостаточно данных" instead of inventing numbers.
/// Every method filters by the branches the caller may see (null = all branches, admin only).
/// </summary>
public interface IDistributionAnalyticsSource
{
    bool Available { get; }
    Task<IReadOnlyList<StockPoint>> StockAsync(long[]? branches, CancellationToken ct);
    Task<IReadOnlyList<LotPoint>> LotsAsync(long[]? branches, CancellationToken ct);
    /// <summary>Delivered quantities and amounts by delivery date (a sale is recognised on delivery).</summary>
    Task<IReadOnlyList<ShipmentPoint>> ShipmentsAsync(long[]? branches, DateOnly from, DateOnly to, CancellationToken ct);
}

/// <summary>Default source when the distribution module is not part of the build.</summary>
public sealed class NoDistributionData : IDistributionAnalyticsSource
{
    public bool Available => false;
    public Task<IReadOnlyList<StockPoint>> StockAsync(long[]? branches, CancellationToken ct) => Task.FromResult<IReadOnlyList<StockPoint>>([]);
    public Task<IReadOnlyList<LotPoint>> LotsAsync(long[]? branches, CancellationToken ct) => Task.FromResult<IReadOnlyList<LotPoint>>([]);
    public Task<IReadOnlyList<ShipmentPoint>> ShipmentsAsync(long[]? branches, DateOnly from, DateOnly to, CancellationToken ct) => Task.FromResult<IReadOnlyList<ShipmentPoint>>([]);
}
