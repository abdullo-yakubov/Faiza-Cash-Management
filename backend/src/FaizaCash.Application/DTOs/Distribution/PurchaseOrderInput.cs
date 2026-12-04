namespace FaizaDistribution.Application;

public sealed record PurchaseOrderInput(long SupplierId, long WarehouseId, DateOnly OrderDate, DateOnly? ExpectedDate, string? Note, List<PurchaseOrderLineInput> Lines, Guid RequestKey);
public sealed record PurchaseOrderLineInput(long ProductId, decimal Quantity, decimal UnitPrice);
public sealed record PurchaseReceiptInput(Guid RequestKey, DateOnly Date, List<PurchaseReceiptLineInput> Lines, string? Reason);
public sealed record PurchaseReceiptLineInput(long ProductId, decimal Quantity, string? LotNumber, DateOnly? ProductionDate, DateOnly? ExpiryDate, long? LocationId);
