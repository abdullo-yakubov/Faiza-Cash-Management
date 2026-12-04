namespace FaizaDistribution.Application;

/// <summary>Заявка на банковский платёж или комиссию; SettlementId — кредиторская задолженность, которую погасит проведение.</summary>
public sealed record PaymentRequestInput(long BankAccountId, DateOnly Date, string? Kind, decimal Amount, string? Description, string? Reference, long? CounterpartyId, long? CategoryId, long? SettlementId, Guid RequestKey);
