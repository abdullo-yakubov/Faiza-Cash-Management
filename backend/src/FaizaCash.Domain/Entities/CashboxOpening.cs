namespace FaizaDistribution.Domain;

public class CashboxOpening
{
    public long Id { get; set; }
    public long CashboxId { get; set; }
    public Cashbox Cashbox { get; set; } = null!;
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public Guid CreatedBy { get; set; }
    public string? Basis { get; set; }
}
