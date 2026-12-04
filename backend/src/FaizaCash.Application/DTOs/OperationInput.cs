namespace FaizaDistribution.Application;

public sealed record OperationInput(long CashboxId, DateOnly Date, string? Type, decimal Amount, string? Description, long CategoryId, long? CounterpartyId, short? DocumentTypeId, Guid RequestKey);
