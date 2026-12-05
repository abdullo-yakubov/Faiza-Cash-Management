namespace FaizaDistribution.Domain;

/// <summary>Строка неизменяемого журнала складских движений. Quantity со знаком, в базовых единицах.</summary>
public class StockMovement
{
    public long Id { get; set; }
    public long WarehouseId { get; set; }
    public long LocationId { get; set; }
    public long ProductId { get; set; }
    public long LotId { get; set; }
    public string State { get; set; } = "available";
    public decimal Quantity { get; set; }
    public string DocumentType { get; set; } = "";
    public long DocumentId { get; set; }
    public string DocumentNumber { get; set; } = "";
    public string? Reason { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
