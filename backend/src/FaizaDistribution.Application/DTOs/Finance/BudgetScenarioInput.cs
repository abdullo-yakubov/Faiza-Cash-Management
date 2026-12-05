namespace FaizaDistribution.Application;

public sealed record BudgetScenarioInput(string? Code, string? Name, decimal InflowFactor, decimal OutflowFactor, string? Note);
