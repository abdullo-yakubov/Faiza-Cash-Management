namespace FaizaDistribution.Application;

public sealed record OperationPatch(long? CashboxId, DateOnly? Date, string? Type, decimal? Amount, string? Description, long? CategoryId, long? CounterpartyId, short? DocumentTypeId, int Version, bool ClearCounterparty = false);
