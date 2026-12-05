namespace FaizaDistribution.Domain;

/// <summary>Остаток партии в ячейке в определённом состоянии. Резерв не может превышать наличие.</summary>
public class StockBalance
{
    public long Id { get; set; }
    public long WarehouseId { get; set; }
    public long LocationId { get; set; }
    public StorageLocation Location { get; set; } = null!;
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public long LotId { get; set; }
    public StockLot Lot { get; set; } = null!;
    public string State { get; set; } = "available";
    public decimal OnHand { get; set; }
    public decimal Reserved { get; set; }
}
