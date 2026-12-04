namespace FaizaDistribution.Domain;

public class Settlement
{
    public long Id { get; set; }
    public long CounterpartyId { get; set; }
    public Counterparty Counterparty { get; set; } = null!;
    public string? CounterpartyNameSnapshot { get; set; }
    public string Direction { get; set; } = "receivable";
    public string BasisType { get; set; } = "manual";
    public string BasisReference { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public string Status { get; set; } = "open";
    public long? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public Guid? ResponsibleId { get; set; }
    public User? Responsible { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid? CreatedBy { get; set; }
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>Модуль-источник долга (например, sales, purchases, integration:1c) — V10, контракт ISettlementService.</summary>
    public string? SourceModule { get; set; }
    public string? SourceDocumentType { get; set; }
    public long? SourceDocumentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<PaymentAllocation> Allocations { get; set; } = [];
}
