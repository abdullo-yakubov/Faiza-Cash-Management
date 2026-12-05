namespace FaizaDistribution.Application;

/// <summary>Автомобиль автопарка.</summary>
public sealed record VehicleInput(long BranchId, string PlateNumber, string Model, decimal CapacityKg, bool Refrigerated, bool? Active);
