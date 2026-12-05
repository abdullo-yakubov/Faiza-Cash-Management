using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Изменяет складские остатки и пишет журнал движений. Порядок блокировок фиксирован (ячейка, партия, состояние),
/// поэтому встречные документы не взаимоблокируются. Строка остатка читается под FOR UPDATE и меняется SQL-выражением:
/// параллельный запрос ждёт и видит уже изменённое количество. CHECK-ограничения таблицы — последний рубеж.
/// </summary>
public sealed class StockService(CashDb db) : IStockService
{
    public static readonly string[] States = ["available", "quarantine", "blocked"];

    sealed class BalanceRow
    {
        public long Id { get; set; }
        public decimal OnHand { get; set; }
        public decimal Reserved { get; set; }
    }

    public async Task Apply(IReadOnlyList<StockEntry> entries, StockSource source, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Stock changes require an open transaction.");
        var net = entries.GroupBy(e => e.Key)
            .Select(g => new StockEntry(g.Key, g.Sum(x => x.Quantity)))
            .Where(e => e.Quantity != 0)
            .OrderBy(e => e.Key.LocationId).ThenBy(e => e.Key.LotId).ThenBy(e => e.Key.State, StringComparer.Ordinal)
            .ToList();
        if (net.Count == 0) return;
        await Validate(net, ct);
        foreach (var e in net)
        {
            var k = e.Key;
            if (e.Quantity > 0)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "DistStockBalances" ("WarehouseId","LocationId","ProductId","LotId","State","OnHand","Reserved")
                    VALUES ({k.WarehouseId},{k.LocationId},{k.ProductId},{k.LotId},{k.State},0,0)
                    ON CONFLICT ("LocationId","LotId","State") DO NOTHING
                    """, ct);
            var row = await Lock(k, ct);
            var available = row is null ? 0m : row.OnHand - row.Reserved;
            if (e.Quantity < 0 && available < -e.Quantity)
                throw new BusinessException($"Недостаточно товара: доступно {available:0.###}, требуется {-e.Quantity:0.###}.", 409);
            await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "DistStockBalances" SET "OnHand" = "OnHand" + {e.Quantity} WHERE "Id" = {row!.Id}""", ct);
            db.Set<StockMovement>().Add(new StockMovement
            {
                WarehouseId = k.WarehouseId, LocationId = k.LocationId, ProductId = k.ProductId, LotId = k.LotId, State = k.State, Quantity = e.Quantity,
                DocumentType = source.DocumentType, DocumentId = source.DocumentId, DocumentNumber = source.DocumentNumber, Reason = source.Reason, CreatedBy = source.Actor,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Блокирует строку остатка до конца транзакции. Нет строки — нет остатка.</summary>
    async Task<BalanceRow?> Lock(StockKey k, CancellationToken ct) =>
        (await db.Database.SqlQuery<BalanceRow>($"""
            SELECT "Id","OnHand","Reserved" FROM "DistStockBalances"
            WHERE "LocationId" = {k.LocationId} AND "LotId" = {k.LotId} AND "State" = {k.State} FOR UPDATE
            """).ToListAsync(ct)).SingleOrDefault();

    public async Task<(decimal OnHand, decimal Reserved)> LockQuantity(StockKey key, CancellationToken ct = default)
    {
        var row = await Lock(key, ct);
        return row is null ? (0m, 0m) : (row.OnHand, row.Reserved);
    }

    async Task Validate(List<StockEntry> entries, CancellationToken ct)
    {
        var locationIds = entries.Select(e => e.Key.LocationId).Distinct().ToArray();
        var lotIds = entries.Select(e => e.Key.LotId).Distinct().ToArray();
        var locations = await db.Set<StorageLocation>().AsNoTracking().Where(l => locationIds.Contains(l.Id))
            .Select(l => new { l.Id, l.WarehouseId, l.Active, ZoneActive = l.Zone.Active, l.Zone.Kind, l.Zone.StorageCondition }).ToDictionaryAsync(l => l.Id, ct);
        var lots = await db.Set<StockLot>().AsNoTracking().Where(l => lotIds.Contains(l.Id))
            .Select(l => new { l.Id, l.ProductId, l.Product.StorageCondition }).ToDictionaryAsync(l => l.Id, ct);
        foreach (var e in entries)
        {
            var k = e.Key;
            if (!States.Contains(k.State) || !Quantity.IsValid(Math.Abs(e.Quantity))) throw new BusinessException("Проверьте количество и состояние товара.", 400);
            if (!locations.TryGetValue(k.LocationId, out var location) || location.WarehouseId != k.WarehouseId) throw new BusinessException("Ячейка не принадлежит складу.", 400);
            if (!lots.TryGetValue(k.LotId, out var lot) || lot.ProductId != k.ProductId) throw new BusinessException("Партия не принадлежит товару.", 400);
            if (e.Quantity > 0)
            {
                if (!location.Active || !location.ZoneActive) throw new BusinessException("Ячейка неактивна.", 409);
                // Охлаждаемый и замороженный товар хранится только в зоне с тем же температурным режимом.
                if (location.Kind == "storage" && location.StorageCondition != lot.StorageCondition)
                    throw new BusinessException("Условия хранения зоны не подходят для товара.", 409);
                if (location.Kind == "quarantine" && k.State == "available")
                    throw new BusinessException("В зоне карантина товар не может быть доступен для продажи.", 409);
            }
        }
    }

    public async Task<long> ResolveLot(long productId, string? lotNumber, DateOnly? productionDate, DateOnly? expiryDate, long? supplierId, CancellationToken ct = default)
    {
        var product = await db.Set<Product>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new BusinessException("Товар не найден.", 400);
        string number;
        if (!product.TrackLots)
        {
            (number, productionDate, expiryDate) = ("—", null, null);
        }
        else
        {
            number = lotNumber?.Trim() ?? "";
            if (number.Length is < 1 or > 60 || number.Contains('\0')) throw new BusinessException("Укажите номер партии (до 60 символов).", 400);
            if (expiryDate is null && productionDate is { } made && product.ShelfLifeDays is { } days) expiryDate = made.AddDays(days);
            if (expiryDate is null && product.ShelfLifeDays is not null) throw new BusinessException("Укажите срок годности или дату производства партии.", 400);
            if (expiryDate < productionDate) throw new BusinessException("Срок годности раньше даты производства.", 400);
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DistStockLots" ("ProductId","LotNumber","ProductionDate","ExpiryDate","SupplierId","ReceivedAt")
            VALUES ({productId},{number},{productionDate},{expiryDate},{supplierId},{DateTime.UtcNow})
            ON CONFLICT ("ProductId","LotNumber","ExpiryDate") DO NOTHING
            """, ct);
        return await db.Set<StockLot>().AsNoTracking()
            .Where(l => l.ProductId == productId && l.LotNumber == number && l.ExpiryDate == expiryDate)
            .Select(l => l.Id).SingleAsync(ct);
    }
}
