namespace FaizaDistribution.Domain;

public class AuditEvent
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public long? EntityId { get; set; }
    public string Details { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? UserRole { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public Guid? SessionId { get; set; }
    public long? BranchId { get; set; }
    public long? CashboxId { get; set; }
    public long? ShiftId { get; set; }
    public string? Reason { get; set; }
    public string Result { get; set; } = "success";
    public string? CorrelationId { get; set; }
}
