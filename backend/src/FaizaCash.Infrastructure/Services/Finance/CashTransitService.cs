using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Деньги в пути (передача в другую кассу и инкассация на счёт). Отправка проводит РКО кассы-источника, приём —
/// ПКО кассы-получателя или поступление на счёт. Пока статус in_transit, сумма не входит ни в один остаток.
/// Порядок блокировок: перемещение → касса → смена → банковский счёт.
/// </summary>
public sealed class CashTransitService(CashDb db, Audit audit, ICashboxAccess access) : ICashTransitService
{
    public async Task<FinanceResult<CashTransit>> Dispatch(CashTransitInput x, Guid userId, CancellationToken ct = default)
    {
        var kind = x.Kind?.Trim().ToLowerInvariant();
        if (kind is not ("cash_to_cash" or "collection") || !Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.CourierId == Guid.Empty
            || kind == "cash_to_cash" && (x.TargetCashboxId is null || x.TargetBankAccountId is not null || x.TargetCashboxId == x.SourceCashboxId)
            || kind == "collection" && (x.TargetBankAccountId is null || x.TargetCashboxId is not null))
            throw new BusinessException("Проверьте вид перемещения, получателя и сумму.", 400);
        var description = FinanceLedger.Text(x.Description, 500, "Укажите основание (до 500 символов).");
        await access.Require(userId, x.SourceCashboxId, ct);
        return await Serializable(async () =>
        {
            var saved = await db.CashTransits.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
            if (saved is not null)
                return saved.Kind == kind && saved.SourceCashboxId == x.SourceCashboxId && saved.TargetCashboxId == x.TargetCashboxId && saved.TargetBankAccountId == x.TargetBankAccountId
                    && saved.Amount == x.Amount && saved.CourierId == x.CourierId && saved.Description == description
                    ? new FinanceResult<CashTransit>(saved, true) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
            if (!await db.Users.AnyAsync(u => u.Id == x.CourierId && u.Active, ct)) throw new BusinessException("Сотрудник, перевозящий деньги, не найден.", 400);
            var source = await db.Cashboxes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == x.SourceCashboxId, ct) ?? throw new BusinessException("Касса не найдена.", 404);
            if (kind == "cash_to_cash")
            {
                var target = await db.Cashboxes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == x.TargetCashboxId && c.Active, ct) ?? throw new BusinessException("Касса-получатель не найдена.", 404);
                if (target.CurrencyId != source.CurrencyId) throw new BusinessException("Валюта касс различается.", 400);
            }
            else
            {
                var account = await db.BankAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == x.TargetBankAccountId && a.Active, ct) ?? throw new BusinessException("Банковский счёт не найден.", 404);
                if (account.CurrencyId != source.CurrencyId) throw new BusinessException("Валюта кассы и счёта различается.", 400);
            }
            var today = BusinessClock.Today;
            var cash = await FinanceLedger.LockCashbox(db, x.SourceCashboxId, today, ct);
            var transit = new CashTransit
            {
                Number = $"CIT-{today.Year}-{await Numbers.Next(db, "cash_transit", today.Year, ct):D6}", Kind = kind!, SourceCashboxId = x.SourceCashboxId,
                TargetCashboxId = x.TargetCashboxId, TargetBankAccountId = x.TargetBankAccountId, Amount = x.Amount, Description = description, CourierId = x.CourierId,
                DispatchDate = today, RequestKey = x.RequestKey, CreatedBy = userId
            };
            db.CashTransits.Add(transit);
            await db.SaveChangesAsync(ct);
            var operation = await FinanceLedger.PostCash(db, cash, today, "expense", x.Amount, FinanceLedger.TransitCategory,
                $"{(kind == "collection" ? "Инкассация" : "Передача в кассу")} {transit.Number}: {description}", "ПУТЬ", userId, ct);
            await db.SaveChangesAsync(ct);
            transit.DispatchOperationId = operation.Id;
            await db.SaveChangesAsync(ct);
            await audit.Add(userId, "cash_transit_dispatched", "cash_transit", transit.Id, new { transit.Number, transit.Kind, transit.Amount, operation.DocumentNumber, transit.CourierId },
                new AuditScope(CashboxId: cash.Box.Id, ShiftId: cash.Shift.Id, BranchId: cash.Box.BranchId));
            return new FinanceResult<CashTransit>(transit, false);
        }, ct);
    }

    public Task<CashTransit> Receive(long id, TransitReceiveInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var transit = await Lock(id, ct);
        if (transit.Kind == "cash_to_cash") await access.Require(userId, transit.TargetCashboxId!.Value, ct);
        if (transit.CourierId == userId || transit.CreatedBy == userId) throw new BusinessException("Принять деньги должен другой сотрудник, а не отправитель или перевозчик.", 403);
        var (status, shortage, error) = TransitRules.Receive(transit.Status, transit.Amount, x.ReceivedAmount, x.Note);
        if (error is not null) throw new BusinessException(error, transit.Status == TransitRules.InTransit ? 400 : 409);
        var today = BusinessClock.Today;
        if (transit.Kind == "cash_to_cash")
        {
            var cash = await FinanceLedger.LockCashbox(db, transit.TargetCashboxId!.Value, today, ct);
            var op = await FinanceLedger.PostCash(db, cash, today, "income", x.ReceivedAmount, FinanceLedger.TransitCategory, $"Приём из кассы, перемещение {transit.Number}", "ПУТЬ", userId, ct);
            await db.SaveChangesAsync(ct);
            transit.ReceiveOperationId = op.Id;
        }
        else
        {
            var account = (await FinanceLedger.LockAccounts(db, [transit.TargetBankAccountId!.Value], ct))[0];
            var row = await FinanceLedger.PostBank(db, account, today, "income", "collection_in", x.ReceivedAmount, $"Инкассация {transit.Number}", userId, null, ct);
            row.CashTransitId = transit.Id;
            await db.SaveChangesAsync(ct);
            transit.ReceiveBankTransactionId = row.Id;
        }
        (transit.Status, transit.ReceivedAmount, transit.ShortageAmount, transit.DiscrepancyNote, transit.ReceiveDate, transit.ReceivedBy, transit.ReceivedAt) =
            (status, x.ReceivedAmount, shortage > 0 ? shortage : null, shortage > 0 ? x.Note!.Trim() : null, today, userId, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, shortage > 0 ? "cash_transit_discrepancy" : "cash_transit_received", "cash_transit", id, new { transit.Number, transit.Amount, transit.ReceivedAmount, transit.ShortageAmount },
            new AuditScope(CashboxId: transit.TargetCashboxId, Reason: transit.DiscrepancyNote, Result: shortage > 0 ? "discrepancy" : "success"));
        return transit;
    }, ct);

    public Task<CashTransit> Return(long id, TransitNoteInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var note = FinanceLedger.Text(x.Note, 500, "Укажите причину возврата (до 500 символов).");
        var transit = await Lock(id, ct);
        await access.Require(userId, transit.SourceCashboxId, ct);
        if (transit.Status != TransitRules.InTransit) throw new BusinessException("Вернуть можно только деньги в пути.", 409);
        var today = BusinessClock.Today;
        var cash = await FinanceLedger.LockCashbox(db, transit.SourceCashboxId, today, ct);
        var op = await FinanceLedger.PostCash(db, cash, today, "income", transit.Amount, FinanceLedger.TransitCategory, $"Возврат перемещения {transit.Number}: {note}", "ПУТЬ", userId, ct);
        await db.SaveChangesAsync(ct);
        (transit.Status, transit.ReturnOperationId, transit.ResolutionNote, transit.ResolvedBy, transit.ResolvedAt) = (TransitRules.Returned, op.Id, note, userId, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "cash_transit_returned", "cash_transit", id, new { transit.Number, transit.Amount }, new AuditScope(CashboxId: transit.SourceCashboxId, Reason: note));
        return transit;
    }, ct);

    /// <summary>Решение бухгалтера по расхождению: недостача признаётся с пояснением (деньги не создаются и не исчезают повторно).</summary>
    public Task<CashTransit> Resolve(long id, TransitNoteInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var note = FinanceLedger.Text(x.Note, 500, "Опишите решение по расхождению (до 500 символов).");
        var transit = await Lock(id, ct);
        if (transit.Status != TransitRules.Discrepancy) throw new BusinessException("Решение принимается только по перемещению с расхождением.", 409);
        if (transit.CourierId == userId || transit.ReceivedBy == userId) throw new BusinessException("Решение по расхождению принимает сотрудник, не участвовавший в перевозке и приёме.", 403);
        (transit.Status, transit.ResolutionNote, transit.ResolvedBy, transit.ResolvedAt) = (TransitRules.Resolved, note, userId, DateTime.UtcNow);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "cash_transit_resolved", "cash_transit", id, new { transit.Number, transit.ShortageAmount }, new AuditScope(CashboxId: transit.SourceCashboxId, Reason: note));
        return transit;
    }, ct);

    async Task<CashTransit> Lock(long id, CancellationToken ct) =>
        await db.CashTransits.FromSqlInterpolated($"SELECT * FROM \"CashTransits\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct) ?? throw new BusinessException("Перемещение не найдено.", 404);

    async Task<T> Serializable<T>(Func<Task<T>> work, CancellationToken ct)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception ex) when (BankingService.FindPostgres(ex) is { SqlState: Npgsql.PostgresErrorCodes.SerializationFailure or Npgsql.PostgresErrorCodes.DeadlockDetected })
        {
            throw new BusinessException("Операция конфликтует с другой транзакцией. Повторите попытку.", 409);
        }
    }
}
