namespace FaizaDistribution.Application;

public sealed record StockDocumentInput(string Kind, long WarehouseId, long? TargetWarehouseId, DateOnly Date, string? Reason, List<StockDocumentLineInput> Lines, Guid RequestKey);
