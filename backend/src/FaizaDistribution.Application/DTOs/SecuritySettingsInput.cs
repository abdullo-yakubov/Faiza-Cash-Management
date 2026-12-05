namespace FaizaDistribution.Application;

public sealed record SecuritySettingsInput(int? IdleLockMinutes, int? SessionAbsoluteHours, decimal? ApprovalThreshold, bool ClearApprovalThreshold = false);
