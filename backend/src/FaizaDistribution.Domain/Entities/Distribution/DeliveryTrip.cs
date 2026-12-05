namespace FaizaDistribution.Domain;

/// <summary>
/// Рейс доставки: автомобиль, водитель, отгрузки. Состояния: planned → loading → in_progress → completed; отмена до выезда.
/// Загрузка рейса не превышает грузоподъёмность; охлаждаемый товар — только рефрижератором (TripRules).
/// </summary>
public class DeliveryTrip
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long BranchId { get; set; }
    public DateOnly Date { get; set; }
    public long VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public long DriverId { get; set; }
    public Driver Driver { get; set; } = null!;
    public string Status { get; set; } = "planned";
    public string? Route { get; set; }
    public int? StartOdometer { get; set; }
    public int? EndOdometer { get; set; }
    public string? Note { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public List<Shipment> Shipments { get; set; } = [];
}
