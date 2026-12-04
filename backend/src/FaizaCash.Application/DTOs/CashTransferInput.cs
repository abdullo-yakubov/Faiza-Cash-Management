namespace FaizaDistribution.Application;

public sealed record CashTransferInput(long SourceCashboxId, long TargetCashboxId, DateOnly Date, decimal Amount, string? Description, Guid RequestKey);
