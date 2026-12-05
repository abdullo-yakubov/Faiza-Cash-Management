namespace FaizaDistribution.Application;

public sealed record BankReversalInput(string? Reason, DateOnly? Date, Guid RequestKey);
