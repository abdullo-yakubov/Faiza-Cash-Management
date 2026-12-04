namespace FaizaDistribution.Application;

public sealed record CashboxPatch(string? Name, bool? Active, decimal? BalanceLimit, Guid? ResponsibleUserId = null, bool ClearResponsible = false);
