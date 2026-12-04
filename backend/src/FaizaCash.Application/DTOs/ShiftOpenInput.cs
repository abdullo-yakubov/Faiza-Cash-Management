namespace FaizaDistribution.Application;

public sealed record ShiftOpenInput(long CashboxId, DateOnly Date, decimal OpeningBalance);
