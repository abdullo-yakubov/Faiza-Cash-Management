namespace FaizaDistribution.Domain;

/// <summary>История решений по документу, требующему согласования.</summary>
public class OperationApproval
{
    public long Id { get; set; }
    public long OperationId { get; set; }
    public string Action { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
