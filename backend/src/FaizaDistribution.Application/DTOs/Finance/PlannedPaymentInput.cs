namespace FaizaDistribution.Application;

/// <summary>Direction: inflow — планируемое поступление, outflow — планируемый расход.</summary>
public sealed record PlannedPaymentInput(string? Direction, DateOnly Date, decimal Amount, string? Description, long? BranchId, long? CategoryId, long? CounterpartyId, long? SettlementId, Guid RequestKey);
