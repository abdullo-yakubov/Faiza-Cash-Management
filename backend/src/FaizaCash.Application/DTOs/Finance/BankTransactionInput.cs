namespace FaizaDistribution.Application;

/// <summary>Kind: receipt, payment или fee (банковская комиссия). Type выводится из Kind.</summary>
public sealed record BankTransactionInput(long BankAccountId, DateOnly Date, string? Kind, decimal Amount, string? Description, string? Reference, long? CounterpartyId, long? CategoryId, Guid RequestKey);
