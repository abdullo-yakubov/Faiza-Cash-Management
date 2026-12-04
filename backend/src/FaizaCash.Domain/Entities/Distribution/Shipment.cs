namespace FaizaDistribution.Domain;

/// <summary>
/// Отгрузка по заказу клиента: списывает товар со склада и создаёт дебиторскую задолженность через ISettlementService.
/// Проведённая отгрузка не меняется; исправление — возврат. Доставка подтверждается отдельно (получатель, время).
/// Статусы: posted → delivered; returned — весь товар вернулся.
/// </summary>
public class Shipment
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long SalesOrderId { get; set; }
    public SalesOrder SalesOrder { get; set; } = null!;
    public long WarehouseId { get; set; }
    public DateOnly Date { get; set; }
    public string Status { get; set; } = "posted";
    public decimal Amount { get; set; }
    public decimal WeightKg { get; set; }
    public long? SettlementId { get; set; }
    public long? TripId { get; set; }
    public DeliveryTrip? Trip { get; set; }
    public string? ReceivedByName { get; set; }
    public string? DeliveryNote { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public Guid? DeliveredBy { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<ShipmentLine> Lines { get; set; } = [];
}
