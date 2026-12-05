namespace FaizaDistribution.Domain;

/// <summary>Платёжный календарь: планируемое поступление (inflow) или расход (outflow). Не меняет фактический остаток.</summary>
public class PlannedPayment
{
    public long Id { get; set; }
    public string Direction { get; set; } = "outflow";
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public long? BranchId { get; set; }
    public long? CategoryId { get; set; }
    public long? CounterpartyId { get; set; }
    public long? SettlementId { get; set; }
    public string Status { get; set; } = "planned";
    public string? CancelReason { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
