namespace FaizaDistribution.Application;

/// <summary>Маркетинговая кампания с плановым бюджетом.</summary>
public sealed record MarketingCampaignInput(string Name, string Kind, long? BrandId, long? BranchId, long? CounterpartyId, string? ContractReference, DateOnly StartDate, DateOnly EndDate, decimal Budget, string? Note, Guid RequestKey);
