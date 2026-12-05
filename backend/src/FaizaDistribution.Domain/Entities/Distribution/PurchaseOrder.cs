namespace FaizaDistribution.Domain;

public sealed class PurchaseOrder
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long SupplierId { get; set; }
    public Counterparty Supplier { get; set; } = null!;
    public long WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public string Status { get; set; } = "draft";
    public string? Note { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}
