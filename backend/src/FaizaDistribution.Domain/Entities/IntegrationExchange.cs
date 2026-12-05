namespace FaizaDistribution.Domain;

/// <summary>Журнал обмена с внешними системами (1С и др.): один внешний идентификатор — один объект.</summary>
public class IntegrationExchange
{
    public long Id { get; set; }
    public string System { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public long? EntityId { get; set; }
    public string PayloadHash { get; set; } = "";
    public string Status { get; set; } = "applied";
    public string? Error { get; set; }
    public int Attempts { get; set; } = 1;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
