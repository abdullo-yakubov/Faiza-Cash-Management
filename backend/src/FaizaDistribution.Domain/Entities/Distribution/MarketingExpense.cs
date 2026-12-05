namespace FaizaDistribution.Domain;

/// <summary>
/// Расход кампании. Ровно одна ссылка на финансовый документ: проведённый РКО, банковский платёж или кредиторская
/// задолженность перед партнёром (создаётся через ISettlementService). Так расход не учитывается дважды.
/// </summary>
public class MarketingExpense
{
    public long Id { get; set; }
    public long CampaignId { get; set; }
    public MarketingCampaign Campaign { get; set; } = null!;
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public long? OperationId { get; set; }
    public long? BankTransactionId { get; set; }
    public long? SettlementId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
