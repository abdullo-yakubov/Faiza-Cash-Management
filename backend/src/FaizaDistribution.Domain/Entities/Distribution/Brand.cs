namespace FaizaDistribution.Domain;

/// <summary>Бренд продукции.</summary>
public class Brand
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long? ManufacturerId { get; set; }
    public Manufacturer? Manufacturer { get; set; }
    public bool Active { get; set; } = true;
}
