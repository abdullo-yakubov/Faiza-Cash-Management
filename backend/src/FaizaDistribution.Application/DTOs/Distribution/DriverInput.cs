namespace FaizaDistribution.Application;

/// <summary>Водитель филиала.</summary>
public sealed record DriverInput(long BranchId, string FullName, string? Phone, string LicenseNumber, Guid? UserId, bool? Active);
