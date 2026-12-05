namespace FaizaDistribution.Domain;

/// <summary>
/// Перевод между счетами организации. Для разных валют сумма зачисления задаётся явно вместе с курсом
/// и проверяется по правилу <c>CurrencyRules.Convert</c>; одинаковая сумма в разных валютах не подставляется.
/// </summary>
public class BankTransfer
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long SourceAccountId { get; set; }
    public long TargetAccountId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal TargetAmount { get; set; }
    public decimal? Rate { get; set; }
    public string Description { get; set; } = "";
    public long? SourceTransactionId { get; set; }
    public long? TargetTransactionId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
