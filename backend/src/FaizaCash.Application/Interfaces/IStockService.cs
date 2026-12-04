namespace FaizaDistribution.Application;

/// <summary>Остаток в разрезе склад/ячейка/товар/партия/состояние.</summary>
public sealed record StockKey(long WarehouseId, long LocationId, long ProductId, long LotId, string State);

/// <summary>Изменение остатка в базовых единицах: положительное — поступление, отрицательное — расход.</summary>
public sealed record StockEntry(StockKey Key, decimal Quantity);

/// <summary>Документ-основание движения для журнала.</summary>
public sealed record StockSource(string DocumentType, long DocumentId, string DocumentNumber, string? Reason, Guid Actor);

/// <summary>
/// Единственный путь изменения складских остатков. Работает только внутри уже открытой транзакции вызывающего:
/// блокирует строки остатков в детерминированном порядке, проверяет доступное количество, пишет журнал движений.
/// </summary>
public interface IStockService
{
    /// <summary>Расход не может затронуть зарезервированное количество и увести остаток в минус.</summary>
    Task Apply(IReadOnlyList<StockEntry> entries, StockSource source, CancellationToken ct = default);

    /// <summary>Блокирует остаток до конца транзакции и возвращает наличие и резерв (нули, если строки нет).</summary>
    Task<(decimal OnHand, decimal Reserved)> LockQuantity(StockKey key, CancellationToken ct = default);

    /// <summary>Находит или создаёт партию. Для товара без учёта партий используется одна общая партия.</summary>
    Task<long> ResolveLot(long productId, string? lotNumber, DateOnly? productionDate, DateOnly? expiryDate, long? supplierId, CancellationToken ct = default);
}
