namespace FaizaDistribution.Domain;

public class PaymentAllocation
{
    public long Id { get; set; }
    public long SettlementId { get; set; }
    public Settlement Settlement { get; set; } = null!;
    /// <summary>Кассовый платёж. Заполнено ровно одно из OperationId и BankTransactionId (CK_PaymentAllocations_Source).</summary>
    public long? OperationId { get; set; }
    public CashOperation? Operation { get; set; }
    /// <summary>Банковский платёж (V10): поступление по дебиторке или списание по кредиторке.</summary>
    public long? BankTransactionId { get; set; }
    public BankTransaction? BankTransaction { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }
}
