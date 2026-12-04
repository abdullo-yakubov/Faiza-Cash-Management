namespace FaizaDistribution.Domain;

/// <summary>Звено хеш-цепочки журнала. Хранится отдельно, потому что строки журнала неизменяемы.</summary>
public class AuditSeal
{
    public long Seq { get; set; }
    public long EventId { get; set; }
    public string PrevHash { get; set; } = "";
    public string Hash { get; set; } = "";
    public DateTime SealedAt { get; set; } = DateTime.UtcNow;
}
