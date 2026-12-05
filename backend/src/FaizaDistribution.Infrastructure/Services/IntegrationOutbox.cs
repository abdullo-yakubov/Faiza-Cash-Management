using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Публикация событий проведения (D-102). Событие вставляется триггером в транзакции проведения без номера;
/// публикатор под эксклюзивной транзакционной блокировкой присваивает глобальный Sequence только уже
/// зафиксированным событиям и фиксирует весь пакет атомарно. Следующая публикация ждёт снятия блокировки,
/// поэтому номера видимых событий строго возрастают без «дыр в будущем»: читатель, получивший номер N,
/// никогда позже не увидит новое событие с номером меньше N. Курсор Id документа такой гарантии не давал.
/// </summary>
public static class IntegrationOutbox
{
    private const string LockKey = "integration-outbox-publish";
    public const int BatchSize = 5000;

    /// <summary>Публикует ожидающие события; возвращает число опубликованных. Безопасно при нескольких экземплярах API.</summary>
    public static async Task<int> PublishPending(CashDb db, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({LockKey}, 0))", ct);
            // Снимок оператора берётся после получения блокировки: видны все события, зафиксированные к этому моменту.
            var published = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "IntegrationEvents" e SET "Sequence" = nextval('"IntegrationEventSequence"'), "PublishedAt" = now()
                FROM (SELECT "Id" FROM "IntegrationEvents" WHERE "Sequence" IS NULL ORDER BY "Id" LIMIT {BatchSize} FOR UPDATE) p
                WHERE e."Id" = p."Id"
                """, ct);
            await tx.CommitAsync(ct);
            return published;
        });
    }
}
