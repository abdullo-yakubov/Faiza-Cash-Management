namespace FaizaDistribution.Domain;

/// <summary>Строка заказа клиента. Количества — в базовых единицах товара; цена фиксируется при создании заказа.</summary>
public class SalesOrderLine
{
    public long Id { get; set; }
    public long SalesOrderId { get; set; }
    public SalesOrder SalesOrder { get; set; } = null!;
    public long ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Amount { get; set; }
    public decimal ReservedQuantity { get; set; }
    public decimal ShippedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
}
