namespace FaizaDistribution.Application;

/// <summary>Смена состояния кампании: active, completed, cancelled.</summary>
public sealed record CampaignStatusInput(string Status, string? Note);
