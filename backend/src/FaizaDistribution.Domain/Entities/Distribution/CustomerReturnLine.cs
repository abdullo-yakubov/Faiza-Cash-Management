namespace FaizaDistribution.Domain;

/// <summary>Строка возврата клиента: какая строка отгрузки, сколько, куда и в каком состоянии принят товар.</summary>
public class CustomerReturnLine
{
    public long Id { get; set; }
    public long CustomerReturnId { get; set; }
    public CustomerReturn CustomerReturn { get; set; } = null!;
    public long ShipmentLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Amount { get; set; }
    public long LocationId { get; set; }
    public string State { get; set; } = "available";
}
