namespace FaizaDistribution.Domain;

/// <summary>Товар. Количество везде хранится в базовой единице BaseUnit.</summary>
public class Product
{
    public long Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Barcode { get; set; }
    public long? BrandId { get; set; }
    public Brand? Brand { get; set; }
    public long? ManufacturerId { get; set; }
    public Manufacturer? Manufacturer { get; set; }
    public long? CategoryId { get; set; }
    public ProductCategory? Category { get; set; }
    public string BaseUnit { get; set; } = "pcs";
    public string StorageCondition { get; set; } = "dry";
    public int? ShelfLifeDays { get; set; }
    public decimal MinStock { get; set; }
    public decimal WeightKg { get; set; }
    public bool TrackLots { get; set; } = true;
    public string? ImageUrl { get; set; }
    public string? ImageSource { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ProductPackage> Packages { get; set; } = [];
}
