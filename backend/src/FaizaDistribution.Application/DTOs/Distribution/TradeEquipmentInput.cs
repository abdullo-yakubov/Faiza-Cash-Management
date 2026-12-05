namespace FaizaDistribution.Application;

public sealed record TradeEquipmentInput(string Code, string Kind, string Model, string? SerialNumber, long BranchId, string? Note);
