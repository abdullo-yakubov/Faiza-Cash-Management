namespace FaizaDistribution.Application;

/// <summary>
/// Документ-источник долга (контракт с агентом 03, INTEGRATION_CONTRACTS.md §2).
/// SourceDocumentType: shipment | goods_receipt | supplier_return | customer_return | external.
/// Повтор с тем же (SourceModule, SourceDocumentType, SourceDocumentId) и теми же данными возвращает тот же долг,
/// с другими данными — 409.
/// </summary>
public sealed record SettlementSource(string SourceModule, string SourceDocumentType, long SourceDocumentId, string SourceNumber,
    long CounterpartyId, long? BranchId, decimal Amount, DateOnly DueDate, Guid Actor);
