namespace FaizaDistribution.Domain;

/// <summary>
/// Деньги в пути: отправка списывает деньги из кассы-источника (проведённый РКО), приём зачисляет
/// их в кассу или на счёт получателя. Пока статус in_transit, сумма не входит в остаток ни одной кассы.
/// Статусы: in_transit → received | discrepancy → resolved; in_transit → returned.
/// </summary>
public class CashTransit
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    /// <summary>cash_to_cash — передача в другую кассу, collection — инкассация на банковский счёт.</summary>
    public string Kind { get; set; } = "cash_to_cash";
    public long SourceCashboxId { get; set; }
    public long? TargetCashboxId { get; set; }
    public long? TargetBankAccountId { get; set; }
    public decimal Amount { get; set; }
    public decimal? ReceivedAmount { get; set; }
    public decimal? ShortageAmount { get; set; }
    public string Status { get; set; } = "in_transit";
    public string Description { get; set; } = "";
    public Guid CourierId { get; set; }
    public DateOnly DispatchDate { get; set; }
    public DateOnly? ReceiveDate { get; set; }
    public long? DispatchOperationId { get; set; }
    public long? ReceiveOperationId { get; set; }
    public long? ReceiveBankTransactionId { get; set; }
    public long? ReturnOperationId { get; set; }
    public string? DiscrepancyNote { get; set; }
    public string? ResolutionNote { get; set; }
    public Guid? ReceivedBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public Guid? ResolvedBy { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
