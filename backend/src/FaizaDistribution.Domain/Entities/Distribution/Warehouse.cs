namespace FaizaDistribution.Domain;

/// <summary>Склад филиала.</summary>
public class Warehouse
{
    public long Id { get; set; }
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
    /// <summary>stationary — склад филиала; vehicle — мобильный склад машины торгового представителя (Van Selling).</summary>
    public string Kind { get; set; } = "stationary";
    /// <summary>Машина мобильного склада (только для Kind = vehicle).</summary>
    public long? VehicleId { get; set; }
}
