namespace FaizaDistribution.Domain;

/// <summary>
/// Торговое оборудование компании у клиентов (V10.1.1): холодильники, витрины, стеллажи, дисплеи.
/// Состояния: in_stock → installed → (in_stock | repair) → written_off. Установленное оборудование всегда привязано к клиенту.
/// </summary>
public class TradeEquipment
{
    public long Id { get; set; }
    /// <summary>Инвентарный номер, уникален в организации.</summary>
    public string Code { get; set; } = "";
    public string Kind { get; set; } = "fridge";
    public string Model { get; set; } = "";
    public string? SerialNumber { get; set; }
    public long BranchId { get; set; }
    public long? CustomerId { get; set; }
    public string Status { get; set; } = "in_stock";
    public DateOnly? InstalledOn { get; set; }
    public string? Note { get; set; }
    public int Version { get; set; } = 1;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
