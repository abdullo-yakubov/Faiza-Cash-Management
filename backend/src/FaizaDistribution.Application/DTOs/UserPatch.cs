namespace FaizaDistribution.Application;

public sealed record UserPatch(string? FullName, bool? Active, List<string>? Roles, string? Email = null, bool ClearEmail = false);
