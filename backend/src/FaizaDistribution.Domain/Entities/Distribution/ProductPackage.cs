namespace FaizaDistribution.Domain;

/// <summary>Упаковка товара: сколько базовых единиц в одной упаковке.</summary>
public class ProductPackage
{
    public long Id { get; set; }
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Unit { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Factor { get; set; }
    public string? Barcode { get; set; }
}
