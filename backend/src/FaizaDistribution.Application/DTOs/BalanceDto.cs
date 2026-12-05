namespace FaizaDistribution.Application;

public sealed record BalanceDto(long CashboxId, DateOnly Date, decimal Balance);
