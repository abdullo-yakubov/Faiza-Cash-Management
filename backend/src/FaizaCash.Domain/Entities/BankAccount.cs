namespace FaizaDistribution.Domain;

/// <summary>Расчётный счёт организации. Остаток = начальный остаток + проведённые банковские строки.</summary>
public class BankAccount
{
    public long Id { get; set; }
    public long BankId { get; set; }
    public Bank Bank { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Number { get; set; } = "";
    public short CurrencyId { get; set; }
    public Currency Currency { get; set; } = null!;
    public long BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public decimal OpeningBalance { get; set; }
    public DateOnly OpeningDate { get; set; }
    public bool Active { get; set; } = true;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
