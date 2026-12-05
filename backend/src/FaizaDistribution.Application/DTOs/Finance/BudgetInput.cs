namespace FaizaDistribution.Application;

/// <summary>Month — любой день месяца; сохраняется первое число.</summary>
public sealed record BudgetInput(long? BranchId, long CategoryId, DateOnly Month, decimal Amount);
