namespace FaizaDistribution.Domain;

public class CashShift
{
    public long Id { get; set; }
    public long CashboxId { get; set; }
    public DateOnly Date { get; set; }
    public string Status { get; set; } = "open";
    public decimal OpeningBalance { get; set; }
    public decimal? ClosingBalance { get; set; }
    public decimal? ClosingDifference { get; set; }
    public string? ClosingNote { get; set; }
    public Guid OpenedBy { get; set; }
    public Guid? ClosedBy { get; set; }
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAt { get; set; }
    public string? Number { get; set; }
    public string DifferenceStatus { get; set; } = "none";
    public Guid? DifferenceReviewedBy { get; set; }
    public DateTime? DifferenceReviewedAt { get; set; }
    public string? DifferenceReviewNote { get; set; }
}
