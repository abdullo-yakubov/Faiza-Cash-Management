namespace FaizaDistribution.Domain;

/// <summary>Запись истории заявки на платёж: отправка, согласование уровня, согласование, отклонение, отмена, проведение.</summary>
public class PaymentRequestDecision
{
    public long Id { get; set; }
    public long PaymentRequestId { get; set; }
    public PaymentRequest PaymentRequest { get; set; } = null!;
    public string Action { get; set; } = "submitted";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
