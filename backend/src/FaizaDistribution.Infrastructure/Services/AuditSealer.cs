using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Хеш-цепочка журнала аудита. Строки журнала неизменяемы (триггер), поэтому хеши хранятся в отдельной
/// таблице AuditSeals: каждое звено = SHA-256(хеш предыдущего звена + каноническая запись события).
/// Запечатывание выполняется после фиксации событий, одной транзакцией под advisory-блокировкой,
/// и не замедляет финансовые транзакции. Изменение, удаление или вставка задним числом нарушают цепочку.
/// Границы защиты: владелец базы может переписать журнал вместе с цепочкой; это обнаруживается только сравнением
/// с внешней контрольной точкой (последний хеш, выгруженный и сохранённый вне сервера).
/// </summary>
public static class AuditChain
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";
    private const long LockKey = 0x46414953_41554454; // "FAISAUDT"

    public static string Canonical(AuditEvent e)
    {
        static string S(object? value) => value switch
        {
            null => "",
            DateTime d => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        return string.Join('\u001f', new object?[] { e.Id, e.CreatedAt, e.UserId, e.Action, e.Entity, e.EntityId, e.Details, e.UserRole, e.IpAddress, e.UserAgent,
            e.SessionId, e.BranchId, e.CashboxId, e.ShiftId, e.Reason, e.Result, e.CorrelationId }.Select(S));
    }

    public static string Link(string previous, AuditEvent e) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(previous + "\n" + Canonical(e)))).ToLowerInvariant();

    /// <summary>Запечатывает ещё не запечатанные события в порядке Id. Возвращает число новых звеньев.</summary>
    public static async Task<int> SealPending(CashDb db, int batch = 2000, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockKey})", ct);
        var last = await db.AuditSeals.AsNoTracking().OrderByDescending(x => x.Seq).FirstOrDefaultAsync(ct);
        var pending = await db.AuditEvents.AsNoTracking().Where(e => !db.AuditSeals.Any(s => s.EventId == e.Id)).OrderBy(e => e.Id).Take(batch).ToListAsync(ct);
        var previous = last?.Hash ?? Genesis;
        var seq = last?.Seq ?? 0;
        foreach (var e in pending)
        {
            var hash = Link(previous, e);
            db.AuditSeals.Add(new AuditSeal { Seq = ++seq, EventId = e.Id, PrevHash = previous, Hash = hash, SealedAt = DateTime.UtcNow });
            previous = hash;
        }
        if (pending.Count > 0) await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return pending.Count;
    }

    public sealed record Report(bool Valid, long CheckedLinks, long? BrokenAtSeq, long? BrokenEventId, string? Problem, long UnsealedOlderThanFiveMinutes, string LastHash, long LastSeq);

    /// <summary>Пересчитывает всю цепочку и проверяет, что старые события не остались без звена.</summary>
    public static async Task<Report> Verify(CashDb db, CancellationToken ct = default)
    {
        var previous = Genesis;
        long checkedLinks = 0, lastSeq = 0, expectedSeq = 1;
        const int page = 2000;
        while (true)
        {
            var rows = await (from s in db.AuditSeals.AsNoTracking()
                              join e in db.AuditEvents.AsNoTracking() on s.EventId equals e.Id into events
                              from e in events.DefaultIfEmpty()
                              where s.Seq > lastSeq
                              orderby s.Seq
                              select new { s, e }).Take(page).ToListAsync(ct);
            if (rows.Count == 0) break;
            foreach (var row in rows)
            {
                if (row.s.Seq != expectedSeq) return new(false, checkedLinks, row.s.Seq, row.s.EventId, "Пропущено звено цепочки.", 0, previous, lastSeq);
                if (row.e is null) return new(false, checkedLinks, row.s.Seq, row.s.EventId, "Событие журнала удалено.", 0, previous, lastSeq);
                if (row.s.PrevHash != previous || Link(previous, row.e) != row.s.Hash)
                    return new(false, checkedLinks, row.s.Seq, row.s.EventId, "Содержимое события или звена изменено.", 0, previous, lastSeq);
                previous = row.s.Hash; lastSeq = row.s.Seq; expectedSeq++; checkedLinks++;
            }
        }
        var threshold = DateTime.UtcNow.AddMinutes(-5);
        var unsealed = await db.AuditEvents.AsNoTracking().LongCountAsync(e => e.CreatedAt < threshold && !db.AuditSeals.Any(s => s.EventId == e.Id), ct);
        return new(unsealed == 0, checkedLinks, null, null, unsealed == 0 ? null : "Есть события без звена цепочки.", unsealed, previous, lastSeq);
    }
}

/// <summary>Фоновое запечатывание журнала раз в 30 секунд.</summary>
public sealed class AuditSealService(IServiceScopeFactory scopes, ILogger<AuditSealService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CashDb>();
                while (await AuditChain.SealPending(db, ct: stoppingToken) > 0) { }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Audit sealing failed ({ErrorType}).", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
