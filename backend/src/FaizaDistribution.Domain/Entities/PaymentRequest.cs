namespace FaizaDistribution.Domain;

/// <summary>
/// Заявка на банковский платёж (V10). Крупный платёж проводится только через заявку: draft → pending_approval →
/// approved | rejected → posted; отмена до проведения. Согласование не двигает деньги — только проведение, которое
/// заново проверяет уровни, полномочия согласующих и остаток счёта. Изменить можно черновик или отклонённую заявку;
/// изменение возвращает её в черновик, прежние согласования не засчитываются.
/// </summary>
public class PaymentRequest
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public long BankAccountId { get; set; }
    public BankAccount BankAccount { get; set; } = null!;
    public DateOnly Date { get; set; }
    public string Kind { get; set; } = "payment";
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public string? Reference { get; set; }
    public long? CounterpartyId { get; set; }
    public long? CategoryId { get; set; }
    public long? SettlementId { get; set; }
    public string Status { get; set; } = "draft";
    public int RequiredApprovals { get; set; }
    public string? RejectionReason { get; set; }
    public long? BankTransactionId { get; set; }
    public int Version { get; set; } = 1;
    public Guid PostingKey { get; set; } = Guid.NewGuid();
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public List<PaymentRequestDecision> Decisions { get; set; } = [];
}
