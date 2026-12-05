namespace FaizaDistribution.Domain;

/// <summary>Загруженная банковская выписка. Повторная загрузка тех же строк отклоняется по хешу строки.</summary>
public class BankStatementImport
{
    public long Id { get; set; }
    public long BankAccountId { get; set; }
    public string FileName { get; set; } = "";
    public string FileHash { get; set; } = "";
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public decimal? ClosingBalance { get; set; }
    public int LineCount { get; set; }
    public int DuplicateCount { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
