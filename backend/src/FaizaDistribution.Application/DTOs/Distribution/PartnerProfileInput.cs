namespace FaizaDistribution.Application;

public sealed record PartnerProfileInput(bool IsCustomer, bool IsSupplier, bool IsManufacturer, int PaymentTermsDays, decimal? CreditLimit, string? Status, string? Note,
    string? Segment = null, string? Channel = null, string? Region = null, string? Address = null);
