using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Транзакция, к которой можно присоединиться. Если вызывающий уже открыл транзакцию (например, приёмка закупки
/// проводит складской документ и создаёт долг поставщику), сервис работает в ней и не фиксирует её сам;
/// иначе открывает и фиксирует собственную. Так складской документ и бизнес-операция атомарны.
/// </summary>
public sealed class JoinableTransaction : IAsyncDisposable
{
    readonly IDbContextTransaction? own;
    JoinableTransaction(IDbContextTransaction? own) => this.own = own;

    public static async Task<JoinableTransaction> Begin(CashDb db, IsolationLevel level, CancellationToken ct) =>
        new(db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(level, ct) : null);

    public Task Commit(CancellationToken ct) => own?.CommitAsync(ct) ?? Task.CompletedTask;

    public ValueTask DisposeAsync() => own?.DisposeAsync() ?? ValueTask.CompletedTask;
}
