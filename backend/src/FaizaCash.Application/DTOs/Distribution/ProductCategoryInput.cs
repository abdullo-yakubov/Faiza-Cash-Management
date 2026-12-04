namespace FaizaDistribution.Application;

public sealed record ProductCategoryInput(string Name, long? ParentId, bool? Active);
