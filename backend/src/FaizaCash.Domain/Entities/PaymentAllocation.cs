namespace FaizaCash.Domain;

public class PaymentAllocation
{
    public long Id { get; set; }
    public long SettlementId { get; set; }
    public Settlement Settlement { get; set; } = null!;
    public long OperationId { get; set; }
    public CashOperation Operation { get; set; } = null!;
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid CreatedBy { get; set; }
}
