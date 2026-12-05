namespace FaizaDistribution.Application;

public sealed record CashboxInput(string? Code, string? Name, short CurrencyId, decimal? BalanceLimit, long BranchId = 1, Guid? ResponsibleUserId = null);
