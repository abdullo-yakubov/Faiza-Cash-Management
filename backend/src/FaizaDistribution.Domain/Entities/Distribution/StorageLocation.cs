namespace FaizaDistribution.Domain;

/// <summary>Место хранения (ячейка) внутри зоны.</summary>
public class StorageLocation
{
    public long Id { get; set; }
    public long WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public long ZoneId { get; set; }
    public WarehouseZone Zone { get; set; } = null!;
    public string Code { get; set; } = "";
    public bool Active { get; set; } = true;
}
