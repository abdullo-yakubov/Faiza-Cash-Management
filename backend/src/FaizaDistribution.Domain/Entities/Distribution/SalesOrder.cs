namespace FaizaDistribution.Domain;

/// <summary>
/// Заказ клиента (V10, Agent 02). Состояния: draft → confirmed → reserved → partially_shipped → shipped → delivered → closed,
/// отмена — до первой отгрузки. Деньги и товар двигают только отгрузка и возврат, сам заказ — нет.
/// </summary>
public class SalesOrder
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long CustomerId { get; set; }
    public Counterparty Customer { get; set; } = null!;
    public long WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public long? PriceListId { get; set; }
    /// <summary>Торговый представитель, оформивший заказ (сотрудник системы).</summary>
    public Guid? RepresentativeId { get; set; }
    public DateOnly OrderDate { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    public string Status { get; set; } = "draft";
    /// <summary>pre_selling — заказ с доставкой со склада филиала; van_selling — продажа с машины в день визита.</summary>
    public string SalesMode { get; set; } = "pre_selling";
    public decimal TotalAmount { get; set; }
    public string? Note { get; set; }
    public string? CancelReason { get; set; }
    public int Version { get; set; } = 1;
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ConfirmedAt { get; set; }
    public Guid? ConfirmedBy { get; set; }
    public List<SalesOrderLine> Lines { get; set; } = [];
}
