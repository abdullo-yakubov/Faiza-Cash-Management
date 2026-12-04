namespace FaizaDistribution.Application;

public sealed record RepresentativeReceiptInput(Guid RepresentativeId, long CounterpartyId, string? BasisType, string? BasisReference, decimal Amount, long CashboxId, Guid RequestKey);
