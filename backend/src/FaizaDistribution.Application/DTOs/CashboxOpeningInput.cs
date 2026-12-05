namespace FaizaDistribution.Application;

public sealed record CashboxOpeningInput(DateOnly Date, decimal Amount, string? Basis = null);
