namespace FaizaDistribution.Application;

/// <summary>Kind: cash_to_cash (в кассу) или collection (инкассация на счёт). CourierId — кто везёт деньги.</summary>
public sealed record CashTransitInput(string? Kind, long SourceCashboxId, long? TargetCashboxId, long? TargetBankAccountId, decimal Amount, string? Description, Guid CourierId, Guid RequestKey);
