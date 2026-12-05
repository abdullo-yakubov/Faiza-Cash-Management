namespace FaizaDistribution.Domain;

/// <summary>Справочник банков. В демонстрационных данных используются только вымышленные реквизиты.</summary>
public class Bank
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string? Bic { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
