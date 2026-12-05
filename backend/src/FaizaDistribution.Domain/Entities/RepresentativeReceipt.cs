namespace FaizaDistribution.Domain;

public class RepresentativeReceipt
{
    public long Id { get; set; }
    public Guid RepresentativeId { get; set; }
    public long CounterpartyId { get; set; }
    public Counterparty Counterparty { get; set; } = null!;
    public string BasisType { get; set; } = "order";
    public string BasisReference { get; set; } = "";
    public decimal Amount { get; set; }
    public long CashboxId { get; set; }
    public string Status { get; set; } = "collected";
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? HandedOverAt { get; set; }
    public Guid? AcceptedBy { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public long? OperationId { get; set; }
}
