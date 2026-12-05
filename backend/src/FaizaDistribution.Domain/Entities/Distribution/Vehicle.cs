namespace FaizaDistribution.Domain;

/// <summary>Автомобиль автопарка филиала. Координаты GPS не хранятся: интеграции с провайдером нет.</summary>
public class Vehicle
{
    public long Id { get; set; }
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public string PlateNumber { get; set; } = "";
    public string Model { get; set; } = "";
    public decimal CapacityKg { get; set; }
    public bool Refrigerated { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
