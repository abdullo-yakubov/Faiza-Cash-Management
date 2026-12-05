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
}
