namespace FaizaDistribution.Application;

public sealed record PartnerInteractionInput(DateOnly Date, string? Channel, string? Subject, string? Result, DateOnly? NextActionDate, string? NextAction, Guid RequestKey);
