namespace FaizaDistribution.Domain;

/// <summary>
/// Проведённая строка банковского журнала. Строки только добавляются (триггер БД): исправление — сторно
/// отдельной строкой противоположного направления, у исходной заполняется только <see cref="ReversalId"/>.
/// </summary>
public class BankTransaction
{
    public long Id { get; set; }
    public long BankAccountId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>income — поступление на счёт, expense — списание со счёта.</summary>
    public string Type { get; set; } = "income";
    /// <summary>receipt, payment, fee, transfer_in, transfer_out, cash_deposit, cash_withdrawal, collection_in, reversal.</summary>
    public string Kind { get; set; } = "receipt";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public string? Reference { get; set; }
    public long? CounterpartyId { get; set; }
    public long? CategoryId { get; set; }
    public string Number { get; set; } = "";
    public long PostingSeq { get; set; }
    public long? BankTransferId { get; set; }
    public long? CashBankMovementId { get; set; }
    public long? CashTransitId { get; set; }
    public long? ReversalOfId { get; set; }
    public long? ReversalId { get; set; }
    public string? ReversalReason { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
