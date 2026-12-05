namespace FaizaDistribution.Application;

public sealed record WarehouseInput(long BranchId, string Code, string Name, bool? Active, string? Kind = null, long? VehicleId = null);
