namespace FaizaDistribution.Application;

public sealed record ApprovalDecisionInput(int ExpectedVersion, string? Reason = null);
