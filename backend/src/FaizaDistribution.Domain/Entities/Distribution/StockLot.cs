namespace FaizaDistribution.Domain;

/// <summary>Партия товара со сроком годности.</summary>
public class StockLot
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string LotNumber { get; set; } = "";
    public DateOnly? ProductionDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public long? SupplierId { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}
