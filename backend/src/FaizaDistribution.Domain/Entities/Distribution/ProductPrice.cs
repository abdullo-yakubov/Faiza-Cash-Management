namespace FaizaDistribution.Domain;

/// <summary>Цена товара с даты. Только добавляется: история цен не переписывается.</summary>
public class ProductPrice
{
    public long Id { get; set; }
    public long PriceListId { get; set; }
    public PriceList PriceList { get; set; } = null!;
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Price { get; set; }
    public DateOnly ValidFrom { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
