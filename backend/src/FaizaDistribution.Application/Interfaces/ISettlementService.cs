namespace FaizaDistribution.Application;

/// <summary>
/// Денежный контракт для модулей продаж и закупок (агент 03, INTEGRATION_CONTRACTS.md §2).
/// Модули не пишут в Settlements напрямую. Идемпотентность — по (SourceModule, SourceDocumentType, SourceDocumentId).
/// Сервис работает в текущей транзакции CashDb вызывающего и не фиксирует её; без внешней транзакции открывает свою.
/// Права на филиал проверяет вызывающий endpoint. Возвращает Id задолженности.
/// </summary>
public interface ISettlementService
{
    /// <summary>Дебиторская задолженность: контрагент должен организации (отгрузка, возврат поставщику).</summary>
    Task<long> CreateReceivable(SettlementSource source, CancellationToken ct = default);
    /// <summary>Кредиторская задолженность: организация должна контрагенту (приёмка закупки, возврат клиента).</summary>
    Task<long> CreatePayable(SettlementSource source, CancellationToken ct = default);
    /// <summary>Отмена неоплаченного долга при отмене документа-источника; оплаченный — только после сторно платежей (409).</summary>
    Task CancelBySource(string sourceModule, string sourceDocumentType, long sourceDocumentId, string reason, Guid actor, CancellationToken ct = default);
}
