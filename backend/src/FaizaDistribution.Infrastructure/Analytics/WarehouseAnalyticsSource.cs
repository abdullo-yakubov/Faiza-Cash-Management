using FaizaDistribution.Application.Analytics;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Analytics;

internal sealed class WarehouseAnalyticsSource(CashDb db) : IDistributionAnalyticsSource
{
    public bool Available => true;

    private IQueryable<Warehouse> Warehouses(long[]? branches)
    {
        var warehouses = db.Set<Warehouse>().AsNoTracking();
        return branches is null ? warehouses : warehouses.Where(x => branches.Contains(x.BranchId));
    }

    public async Task<IReadOnlyList<StockPoint>> StockAsync(long[]? branches, CancellationToken ct) =>
        await (from balance in db.Set<StockBalance>().AsNoTracking()
               join warehouse in Warehouses(branches) on balance.WarehouseId equals warehouse.Id
               where balance.Product.Active && warehouse.Active
               group balance by new { balance.ProductId, balance.Product.Name, balance.Product.MinStock, balance.WarehouseId, warehouse.BranchId } into rows
               select new StockPoint(rows.Key.ProductId, rows.Key.Name, rows.Key.WarehouseId, rows.Key.BranchId,
                   rows.Sum(x => x.State == "available" ? x.OnHand - x.Reserved : 0m), rows.Key.MinStock, null))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<LotPoint>> LotsAsync(long[]? branches, CancellationToken ct) =>
        await (from balance in db.Set<StockBalance>().AsNoTracking()
               join warehouse in Warehouses(branches) on balance.WarehouseId equals warehouse.Id
               where balance.Lot.ExpiryDate.HasValue && balance.OnHand > 0
               group balance by new { balance.ProductId, balance.Product.Name, balance.WarehouseId, warehouse.BranchId,
                   balance.LotId, balance.Lot.ExpiryDate } into rows
               select new LotPoint(rows.Key.ProductId, rows.Key.Name, rows.Key.WarehouseId, rows.Key.BranchId,
                   rows.Key.LotId, rows.Key.ExpiryDate!.Value, rows.Sum(x => x.OnHand)))
            .ToListAsync(ct);

    // Warehouse issues cannot serve as evidence of completed customer deliveries.
    public Task<IReadOnlyList<ShipmentPoint>> ShipmentsAsync(long[]? branches, DateOnly from, DateOnly to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ShipmentPoint>>([]);
}
