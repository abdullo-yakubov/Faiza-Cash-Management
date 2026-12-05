namespace FaizaDistribution.Application;

/// <summary>Сопоставление строки выписки: с существующей банковской строкой, созданием новой (Create) или пропуском (Ignore).</summary>
public sealed record StatementMatchInput(string? Action, long? BankTransactionId, long? CategoryId, long? CounterpartyId, string? Note, Guid? RequestKey);
