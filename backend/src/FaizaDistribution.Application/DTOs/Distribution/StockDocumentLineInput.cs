namespace FaizaDistribution.Application;

public sealed record StockDocumentLineInput(long ProductId, string? Unit, decimal UnitQuantity, long? LotId, string? LotNumber, DateOnly? ProductionDate, DateOnly? ExpiryDate, long? LocationId, long? TargetLocationId, string? State, string? TargetState, decimal? CountedQuantity);
