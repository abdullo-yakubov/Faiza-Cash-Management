namespace FaizaDistribution.Domain;

/// <summary>
/// Расход автопарка: топливо, техническое обслуживание, ремонт. Обслуживание можно запланировать (planned → done/cancelled).
/// Фактическая оплата — ссылка на проведённый кассовый документ или банковскую строку: деньги здесь повторно не учитываются.
/// </summary>
public class VehicleExpense
{
    public long Id { get; set; }
    public long VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;
    public long? TripId { get; set; }
    public string Kind { get; set; } = "fuel";
    public string Status { get; set; } = "done";
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal? Liters { get; set; }
    public int? Odometer { get; set; }
    public string Description { get; set; } = "";
    public long? OperationId { get; set; }
    public long? BankTransactionId { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
