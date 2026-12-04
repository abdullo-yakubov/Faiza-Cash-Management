namespace FaizaDistribution.Application;

public sealed record ManufacturerInput(string Name, string? Country, long? CounterpartyId, bool? Active);
