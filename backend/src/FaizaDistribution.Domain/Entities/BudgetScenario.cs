namespace FaizaDistribution.Domain;

/// <summary>
/// Сценарий финансового плана (M14): коэффициенты к плановым поступлениям и расходам.
/// Сценарий — только расчёт прогноза: не создаёт проводок и не меняет остатки касс, счетов и задолженности.
/// </summary>
public class BudgetScenario
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal InflowFactor { get; set; } = 1m;
    public decimal OutflowFactor { get; set; } = 1m;
    public string? Note { get; set; }
    public bool Active { get; set; } = true;
    public Guid? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
