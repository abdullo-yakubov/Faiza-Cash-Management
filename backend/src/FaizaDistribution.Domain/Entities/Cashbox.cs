namespace FaizaDistribution.Domain;

public class Cashbox
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public short CurrencyId { get; set; }
    public Currency Currency { get; set; } = null!;
    public decimal? BalanceLimit { get; set; }
    public bool Active { get; set; } = true;
    public CashboxOpening? Opening { get; set; }
    public Guid? ResponsibleUserId { get; set; }
    public DateTime? ArchivedAt { get; set; }
}
