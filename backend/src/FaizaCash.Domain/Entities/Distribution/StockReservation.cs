namespace FaizaDistribution.Domain;

/// <summary>
/// Резерв конкретной партии в ячейке под строку заказа. Сумма активных резервов строки остатка равна его полю Reserved:
/// резерв уменьшает доступное количество, но не наличие. Отгрузка расходует резерв, отмена и закрытие заказа — снимают.
/// </summary>
public class StockReservation
{
    public long Id { get; set; }
    public long SalesOrderLineId { get; set; }
    public SalesOrderLine SalesOrderLine { get; set; } = null!;
    public long StockBalanceId { get; set; }
    public StockBalance StockBalance { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal ConsumedQuantity { get; set; }
    public string Status { get; set; } = "active";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
