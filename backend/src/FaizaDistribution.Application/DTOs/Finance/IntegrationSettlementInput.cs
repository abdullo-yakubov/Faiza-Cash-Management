namespace FaizaDistribution.Application;

public sealed record IntegrationSettlementInput(string? System, string? ExternalId, string? CounterpartyExternalId, string? Direction, string? BasisType, string? BasisReference, decimal TotalAmount, DateOnly DueDate, long? BranchId);
