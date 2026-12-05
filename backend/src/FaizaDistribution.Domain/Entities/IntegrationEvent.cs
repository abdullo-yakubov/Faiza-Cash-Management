namespace FaizaDistribution.Domain;

/// <summary>
/// Событие проведения для внешних систем (transactional outbox). Строку вставляет триггер базы данных в той же транзакции,
/// что и проведение операции, поэтому откат проведения откатывает и событие. Sequence присваивается только
/// зафиксированным событиям под эксклюзивной блокировкой: курсор по Sequence не пропускает поздно зафиксированные документы.
/// </summary>
public class IntegrationEvent
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public int Version { get; set; } = 1;
    /// <summary>payment.posted или payment.reversed (сторно — отдельное событие).</summary>
    public string Type { get; set; } = "";
    public long OperationId { get; set; }
    public long CashboxId { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>Глобальный порядковый номер публикации; null — событие ещё не опубликовано.</summary>
    public long? Sequence { get; set; }
    public DateTime? PublishedAt { get; set; }
}
