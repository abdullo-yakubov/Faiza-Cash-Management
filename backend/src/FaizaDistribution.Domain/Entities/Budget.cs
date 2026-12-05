namespace FaizaDistribution.Domain;

/// <summary>Бюджет подразделения по статье на месяц (Month — первое число месяца). BranchId = null — вся организация.</summary>
public class Budget
{
    public long Id { get; set; }
    public long? BranchId { get; set; }
    public long CategoryId { get; set; }
    public DateOnly Month { get; set; }
    public decimal Amount { get; set; }
    public Guid UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
