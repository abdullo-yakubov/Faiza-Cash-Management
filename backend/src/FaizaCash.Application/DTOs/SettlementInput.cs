namespace FaizaDistribution.Application;

public sealed record SettlementInput(long CounterpartyId, string? Direction, string? BasisType, string? BasisReference, decimal TotalAmount, DateOnly DueDate, long? BranchId = null, Guid? ResponsibleId = null, Guid? RequestKey = null);
