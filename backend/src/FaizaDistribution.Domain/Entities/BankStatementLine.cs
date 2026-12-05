namespace FaizaDistribution.Domain;

/// <summary>Строка выписки: unmatched → matched (сопоставлена с проведённой банковской строкой) или ignored.</summary>
public class BankStatementLine
{
    public long Id { get; set; }
    public long ImportId { get; set; }
    public long BankAccountId { get; set; }
    public DateOnly Date { get; set; }
    public string Type { get; set; } = "income";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public string? Reference { get; set; }
    public string? CounterpartyName { get; set; }
    public string Hash { get; set; } = "";
    public string Status { get; set; } = "unmatched";
    public long? BankTransactionId { get; set; }
    public Guid? MatchedBy { get; set; }
    public DateTime? MatchedAt { get; set; }
    public string? Note { get; set; }
}
