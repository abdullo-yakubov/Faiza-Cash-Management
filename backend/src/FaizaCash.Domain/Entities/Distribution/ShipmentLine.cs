namespace FaizaDistribution.Domain;

/// <summary>Строка отгрузки: конкретная партия из конкретной ячейки (FEFO), сумма — по цене и скидке строки заказа.</summary>
public class ShipmentLine
{
    public long Id { get; set; }
    public long ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;
    public long SalesOrderLineId { get; set; }
    public long ProductId { get; set; }
    public long LotId { get; set; }
    public long LocationId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Amount { get; set; }
    public decimal ReturnedQuantity { get; set; }
}
