namespace FaizaDistribution.Domain;

/// <summary>Строка складского документа.</summary>
public class StockDocumentLine
{
    public long Id { get; set; }
    public long DocumentId { get; set; }
    public StockDocument Document { get; set; } = null!;
    public long ProductId { get; set; }
    public long? LotId { get; set; }
    public long? LocationId { get; set; }
    public long? TargetLocationId { get; set; }
    public string State { get; set; } = "available";
    public string? TargetState { get; set; }
    public string Unit { get; set; } = "";
    public decimal UnitQuantity { get; set; }
    public decimal Quantity { get; set; }
    public decimal? ExpectedQuantity { get; set; }
    public decimal? CountedQuantity { get; set; }
}
