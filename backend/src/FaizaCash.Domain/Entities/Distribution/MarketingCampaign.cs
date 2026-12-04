namespace FaizaDistribution.Domain;

/// <summary>
/// Маркетинговая кампания: акция, дегустация, мерчендайзинг, продвижение бренда, реклама. Бюджет — план; факт —
/// только подтверждённые расходы со ссылкой на финансовый документ. Состояния: planned → active → completed, отмена.
/// </summary>
public class MarketingCampaign
{
    public long Id { get; set; }
    public string Number { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "promotion";
    public long? BrandId { get; set; }
    public Brand? Brand { get; set; }
    public long? BranchId { get; set; }
    /// <summary>Партнёр по договору (агентство, производитель-спонсор).</summary>
    public long? CounterpartyId { get; set; }
    public string? ContractReference { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal Budget { get; set; }
    public string Status { get; set; } = "planned";
    public string? Note { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<MarketingExpense> Expenses { get; set; } = [];
}
