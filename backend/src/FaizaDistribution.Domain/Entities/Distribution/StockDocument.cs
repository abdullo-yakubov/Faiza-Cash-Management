namespace FaizaDistribution.Domain;

/// <summary>Внутренний складской документ: перемещение, списание, инвентаризация, смена состояния, корректировка.</summary>
public class StockDocument
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public string Kind { get; set; } = "transfer";
    public long WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public long? TargetWarehouseId { get; set; }
    public DateOnly Date { get; set; }
    public string Status { get; set; } = "draft";
    public string? Reason { get; set; }
    public long? CorrectsDocumentId { get; set; }
    /// <summary>Документ-основание другого модуля (purchase_order) — задаётся только при создании.</summary>
    public string? SourceType { get; set; }
    public long? SourceId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PostedAt { get; set; }
    public Guid? PostedBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public Guid? ReceivedBy { get; set; }
    public List<StockDocumentLine> Lines { get; set; } = [];
}
