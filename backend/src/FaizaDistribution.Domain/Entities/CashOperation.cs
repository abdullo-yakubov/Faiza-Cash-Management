namespace FaizaDistribution.Domain;

public class CashOperation
{
    public long Id { get; set; }
    public long CashboxId { get; set; }
    public DateOnly Date { get; set; }
    public string Type { get; set; } = "";
    public string Status { get; set; } = "draft";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public long CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public long? CounterpartyId { get; set; }
    public Counterparty? Counterparty { get; set; }
    public string? OrganizationNameSnapshot { get; set; }
    public string? CashboxNameSnapshot { get; set; }
    public string? CashboxCodeSnapshot { get; set; }
    public string? CategoryNameSnapshot { get; set; }
    public string? CounterpartyNameSnapshot { get; set; }
    public short? DocumentTypeId { get; set; }
    public string? DocumentNumber { get; set; }
    public long? ShiftId { get; set; }
    public long? PostingSeq { get; set; }
    public bool IsReversal { get; set; }
    public long? ReversalOfId { get; set; }
    public long? ReversalId { get; set; }
    public string? ReversalReason { get; set; }
    public long? TransferId { get; set; }
    public CashTransfer? Transfer { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public User Author { get; set; } = null!;
    public Guid? PostedBy { get; set; }
    public DateTime? PostedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int Version { get; set; } = 1;
    public bool RequiresApproval { get; set; }
    /// <summary>Сколько разных согласующих нужно (0 — согласование не требуется). V10: многоуровневое согласование.</summary>
    public int RequiredApprovals { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
}
