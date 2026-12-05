namespace FaizaDistribution.Application;

public sealed record ApprovalLimitInput(string? Kind, string? Scope, string? Role, Guid? UserId, long? BranchId, long? CategoryId, decimal Threshold, int Levels);
