namespace FaizaDistribution.Domain;

/// <summary>Зона склада с условием хранения.</summary>
public class WarehouseZone
{
    public long Id { get; set; }
    public long WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string StorageCondition { get; set; } = "dry";
    public string Kind { get; set; } = "storage";
    public bool Active { get; set; } = true;
}
