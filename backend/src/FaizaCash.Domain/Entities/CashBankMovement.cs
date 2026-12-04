namespace FaizaDistribution.Domain;

/// <summary>
/// Внесение наличных на счёт (deposit: РКО кассы + поступление на счёт) или снятие наличных
/// (withdrawal: списание со счёта + ПКО кассы). Обе стороны проводятся в одной транзакции.
/// </summary>
public class CashBankMovement
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public string Direction { get; set; } = "deposit";
    public long CashboxId { get; set; }
    public long BankAccountId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public long? OperationId { get; set; }
    public long? BankTransactionId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
