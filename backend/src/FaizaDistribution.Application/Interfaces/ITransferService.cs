using FaizaDistribution.Domain;

namespace FaizaDistribution.Application;

/// <summary>Результат межкассового перевода. Replayed — повтор запроса с тем же ключом идемпотентности.</summary>
public sealed record TransferResult(CashTransfer Transfer, bool Replayed);

/// <summary>Межкассовый перевод: расходный документ в кассе-отправителе и приходный в кассе-получателе в одной транзакции.</summary>
public interface ITransferService
{
    Task<TransferResult> Create(CashTransferInput input, Guid userId, CancellationToken cancellationToken = default);
}
