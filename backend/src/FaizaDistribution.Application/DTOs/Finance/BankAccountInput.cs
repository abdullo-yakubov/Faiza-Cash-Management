namespace FaizaDistribution.Application;

public sealed record BankAccountInput(long BankId, string? Name, string? Number, short CurrencyId, long BranchId, decimal OpeningBalance, DateOnly OpeningDate);
