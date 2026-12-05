using FaizaDistribution.Domain;

namespace FaizaDistribution.Application;

/// <summary>Результат создания финансового документа. Replayed — повтор запроса с тем же ключом идемпотентности.</summary>
public sealed record FinanceResult<T>(T Value, bool Replayed);

/// <summary>
/// Банковские операции V10. Каждая операция — одна транзакция Serializable; порядок блокировок:
/// касса → смена → банковские счета (по возрастанию Id). Проведённые строки не изменяются, исправление — сторно.
/// </summary>
public interface IBankingService
{
    Task<IReadOnlyDictionary<long, decimal>> Balances(IReadOnlyCollection<long> accountIds, DateOnly date, CancellationToken ct = default);
    Task<FinanceResult<BankTransaction>> Post(BankTransactionInput input, Guid userId, CancellationToken ct = default);
    Task<FinanceResult<BankTransaction>> Reverse(long transactionId, BankReversalInput input, Guid userId, CancellationToken ct = default);
    Task<FinanceResult<BankTransfer>> Transfer(BankTransferInput input, Guid userId, CancellationToken ct = default);
    Task<FinanceResult<CashBankMovement>> CashMovement(CashBankInput input, Guid userId, CancellationToken ct = default);
}
