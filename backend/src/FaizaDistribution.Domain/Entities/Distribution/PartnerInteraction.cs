namespace FaizaDistribution.Domain;

/// <summary>
/// Запись журнала взаимодействий CRM (M06): звонок, визит, встреча, письмо или сообщение партнёру.
/// Записи не изменяются задним числом: исправление — новая запись; следующий шаг закрывается отметкой о выполнении.
/// </summary>
public class PartnerInteraction
{
    public long Id { get; set; }
    public long CounterpartyId { get; set; }
    public Counterparty Counterparty { get; set; } = null!;
    public DateOnly Date { get; set; }
    public string Channel { get; set; } = "call";
    public string Subject { get; set; } = "";
    public string? Result { get; set; }
    public DateOnly? NextActionDate { get; set; }
    public string? NextAction { get; set; }
    public DateTime? NextActionDoneAt { get; set; }
    public Guid RequestKey { get; set; } = Guid.NewGuid();
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
