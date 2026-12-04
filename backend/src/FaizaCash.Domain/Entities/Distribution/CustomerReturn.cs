namespace FaizaDistribution.Domain;

/// <summary>
/// Возврат клиента по отгрузке (в том числе возврат с маршрута). Товар возвращается в выбранную ячейку и состояние,
/// а организация признаёт обязательство перед клиентом — кредиторская задолженность через ISettlementService.
/// </summary>
public class CustomerReturn
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long ShipmentId { get; set; }
    public Shipment Shipment { get; set; } = null!;
    public DateOnly Date { get; set; }
    public string Reason { get; set; } = "";
    public bool FromRoute { get; set; }
    public decimal Amount { get; set; }
    public long? SettlementId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<CustomerReturnLine> Lines { get; set; } = [];
}
