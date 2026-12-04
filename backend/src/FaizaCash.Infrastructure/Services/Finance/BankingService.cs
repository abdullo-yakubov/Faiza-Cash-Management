using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Банковские операции V10: поступления, платежи, комиссии, сторно, переводы между счетами (в том числе межвалютные
/// с явным курсом), внесение и снятие наличных. Каждая операция — одна транзакция Serializable с идемпотентностью по
/// (CreatedBy, RequestKey) и аудитом.
/// </summary>
public sealed class BankingService(CashDb db, Audit audit, ICashboxAccess access) : IBankingService
{
    public async Task<IReadOnlyDictionary<long, decimal>> Balances(IReadOnlyCollection<long> accountIds, DateOnly date, CancellationToken ct = default)
    {
        var ids = accountIds.Distinct().ToArray();
        var openings = await db.BankAccounts.AsNoTracking().Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.OpeningDate <= date ? x.OpeningBalance : 0m, ct);
        var moves = await db.BankTransactions.AsNoTracking().Where(x => ids.Contains(x.BankAccountId) && x.Date <= date).GroupBy(x => x.BankAccountId)
            .Select(g => new { g.Key, Delta = g.Sum(x => x.Type == "income" ? x.Amount : -x.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Delta, ct);
        return ids.Where(openings.ContainsKey).ToDictionary(id => id, id => openings[id] + moves.GetValueOrDefault(id));
    }

    public Task<FinanceResult<BankTransaction>> Post(BankTransactionInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var kind = x.Kind?.Trim().ToLowerInvariant();
        var type = kind switch { "receipt" => "income", "payment" or "fee" => "expense", _ => throw new BusinessException("Вид операции: receipt, payment или fee.", 400) };
        if (!Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue) throw new BusinessException("Проверьте дату, сумму и ключ запроса.", 400);
        var description = FinanceLedger.Text(x.Description, 500, "Укажите назначение (до 500 символов).");
        var reference = string.IsNullOrWhiteSpace(x.Reference) ? null : FinanceLedger.Text(x.Reference, 120, "Номер документа — до 120 символов.");
        var saved = await db.BankTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.BankAccountId == x.BankAccountId && saved.Kind == kind && saved.Amount == x.Amount && saved.Date == x.Date && saved.Description == description
                && saved.Reference == reference && saved.CounterpartyId == x.CounterpartyId && saved.CategoryId == x.CategoryId
                ? new FinanceResult<BankTransaction>(saved, true) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        if (x.CounterpartyId.HasValue && !await db.Counterparties.AnyAsync(c => c.Id == x.CounterpartyId && c.Active, ct)) throw new BusinessException("Контрагент не найден.", 400);
        if (x.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == x.CategoryId && c.Active && c.Type == type, ct)) throw new BusinessException("Укажите активную категорию нужного типа.", 400);
        var account = (await FinanceLedger.LockAccounts(db, [x.BankAccountId], ct))[0];
        var row = await FinanceLedger.PostBank(db, account, x.Date, type, kind!, x.Amount, description, userId, x.RequestKey, ct);
        (row.Reference, row.CounterpartyId, row.CategoryId) = (reference, x.CounterpartyId, x.CategoryId);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "bank_transaction_posted", "bank_transaction", row.Id, new { row.Number, row.BankAccountId, row.Kind, row.Amount }, new AuditScope(BranchId: account.Account.BranchId));
        return new FinanceResult<BankTransaction>(row, false);
    }, ct);

    public Task<FinanceResult<BankTransaction>> Reverse(long id, BankReversalInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var reason = FinanceLedger.Text(x.Reason, 500, "Укажите причину сторно (до 500 символов).");
        if (x.RequestKey == Guid.Empty) throw new BusinessException("Требуется ключ запроса.", 400);
        var saved = await db.BankTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.ReversalOfId == id ? new FinanceResult<BankTransaction>(saved, true) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        var accountId = await db.BankTransactions.Where(t => t.Id == id).Select(t => (long?)t.BankAccountId).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Банковская операция не найдена.", 404);
        var account = (await FinanceLedger.LockAccounts(db, [accountId], ct))[0];
        var original = await db.BankTransactions.FromSqlInterpolated($"SELECT * FROM \"BankTransactions\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ct);
        if (original.Kind == "reversal" || original.ReversalId.HasValue) throw new BusinessException("Эту операцию нельзя сторнировать.", 409);
        if (original.Kind is not ("receipt" or "payment" or "fee"))
            throw new BusinessException("Перевод, внесение или снятие наличных и инкассация сторнируются только целиком обратной операцией.", 409);
        if (await db.BankStatementLines.AnyAsync(l => l.BankTransactionId == id, ct)) throw new BusinessException("Операция сопоставлена с выпиской. Сначала отмените сопоставление.", 409);
        // Сторно отменяет платёж: погашенная им часть задолженностей снова становится неоплаченной (как у кассы).
        foreach (var allocation in await db.PaymentAllocations.Where(a => a.BankTransactionId == id).OrderBy(a => a.SettlementId).ToListAsync(ct))
        {
            var settlement = await db.Settlements.FromSqlInterpolated($"SELECT * FROM \"Settlements\" WHERE \"Id\"={allocation.SettlementId} FOR UPDATE").SingleAsync(ct);
            settlement.PaidAmount -= allocation.Amount;
            settlement.Status = SettlementRules.StatusFor(settlement.TotalAmount, settlement.PaidAmount);
            db.PaymentAllocations.Remove(allocation);
            await db.SaveChangesAsync(ct);
            await audit.Add(userId, "settlement_payment_released", "settlement", settlement.Id, new { bankTransactionId = id, allocation.Amount, settlement.PaidAmount, settlement.Status });
        }
        var date = x.Date ?? BusinessClock.Today;
        if (date < original.Date || date > BusinessClock.Today) throw new BusinessException("Дата сторно не раньше даты операции и не в будущем.", 400);
        var reversal = await FinanceLedger.PostBank(db, account, date, original.Type == "income" ? "expense" : "income", "reversal", original.Amount,
            "СТОРНО: " + original.Description, userId, x.RequestKey, ct);
        (reversal.ReversalOfId, reversal.ReversalReason, reversal.CounterpartyId, reversal.CategoryId, reversal.Reference) = (original.Id, reason, original.CounterpartyId, original.CategoryId, original.Reference);
        await db.SaveChangesAsync(ct);
        original.ReversalId = reversal.Id;
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "bank_transaction_reversed", "bank_transaction", original.Id, new { reversal.Number, original.Amount, reason }, new AuditScope(BranchId: account.Account.BranchId, Reason: reason));
        return new FinanceResult<BankTransaction>(reversal, false);
    }, ct);

    public Task<FinanceResult<BankTransfer>> Transfer(BankTransferInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        if (x.SourceAccountId == x.TargetAccountId || !Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue)
            throw new BusinessException("Некорректные данные перевода между счетами.", 400);
        if (x.TargetAmount.HasValue && !Money.IsValid(x.TargetAmount.Value)) throw new BusinessException("Некорректная сумма зачисления.", 400);
        var description = FinanceLedger.Text(x.Description, 500, "Укажите назначение перевода (до 500 символов).");
        var saved = await db.BankTransfers.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.SourceAccountId == x.SourceAccountId && saved.TargetAccountId == x.TargetAccountId && saved.Date == x.Date && saved.Amount == x.Amount
                && saved.Description == description && (x.TargetAmount is null || x.TargetAmount == saved.TargetAmount) && x.Rate == saved.Rate
                ? new FinanceResult<BankTransfer>(saved, true) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        var locked = await FinanceLedger.LockAccounts(db, [x.SourceAccountId, x.TargetAccountId], ct);
        var source = locked.Single(a => a.Account.Id == x.SourceAccountId);
        var target = locked.Single(a => a.Account.Id == x.TargetAccountId);
        var same = source.Account.CurrencyId == target.Account.CurrencyId;
        var (targetAmount, error) = CurrencyRules.TargetAmount(same, x.Amount, x.TargetAmount, x.Rate);
        if (error is not null) throw new BusinessException(error, 400);
        var transfer = new BankTransfer
        {
            Number = $"BTR-{x.Date.Year}-{await Numbers.Next(db, "bank_transfer", x.Date.Year, ct):D6}", SourceAccountId = source.Account.Id, TargetAccountId = target.Account.Id,
            Date = x.Date, Amount = x.Amount, TargetAmount = targetAmount!.Value, Rate = same ? null : x.Rate, Description = description, RequestKey = x.RequestKey, CreatedBy = userId
        };
        db.BankTransfers.Add(transfer);
        await db.SaveChangesAsync(ct);
        var outRow = await FinanceLedger.PostBank(db, source, x.Date, "expense", "transfer_out", x.Amount, "Перевод между счетами: " + description, userId, null, ct);
        var inRow = await FinanceLedger.PostBank(db, target, x.Date, "income", "transfer_in", transfer.TargetAmount, "Перевод между счетами: " + description, userId, null, ct);
        outRow.BankTransferId = inRow.BankTransferId = transfer.Id;
        await db.SaveChangesAsync(ct);
        (transfer.SourceTransactionId, transfer.TargetTransactionId) = (outRow.Id, inRow.Id);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "bank_transfer_posted", "bank_transfer", transfer.Id, new { transfer.Number, transfer.Amount, transfer.TargetAmount, transfer.Rate }, new AuditScope(BranchId: source.Account.BranchId));
        return new FinanceResult<BankTransfer>(transfer, false);
    }, ct);

    public Task<FinanceResult<CashBankMovement>> CashMovement(CashBankInput x, Guid userId, CancellationToken ct = default) => Serializable(async () =>
    {
        var direction = x.Direction?.Trim().ToLowerInvariant();
        if (direction is not ("deposit" or "withdrawal") || !Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > BusinessClock.Today)
            throw new BusinessException("Проверьте направление, дату и сумму.", 400);
        var description = FinanceLedger.Text(x.Description, 500, "Укажите основание (до 500 символов).");
        await access.Require(userId, x.CashboxId, ct);
        var saved = await db.CashBankMovements.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.Direction == direction && saved.CashboxId == x.CashboxId && saved.BankAccountId == x.BankAccountId && saved.Date == x.Date && saved.Amount == x.Amount && saved.Description == description
                ? new FinanceResult<CashBankMovement>(saved, true) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        // Порядок блокировок V10: касса → смена → банковский счёт.
        var cash = await FinanceLedger.LockCashbox(db, x.CashboxId, x.Date, ct);
        var account = (await FinanceLedger.LockAccounts(db, [x.BankAccountId], ct))[0];
        if (cash.Box.CurrencyId != account.Account.CurrencyId) throw new BusinessException("Валюта кассы и счёта различается. Используйте обмен валюты с явным курсом.", 400);
        var movement = new CashBankMovement
        {
            Number = $"CBM-{x.Date.Year}-{await Numbers.Next(db, "cash_bank", x.Date.Year, ct):D6}", Direction = direction, CashboxId = cash.Box.Id, BankAccountId = account.Account.Id,
            Date = x.Date, Amount = x.Amount, Description = description, RequestKey = x.RequestKey, CreatedBy = userId
        };
        db.CashBankMovements.Add(movement);
        await db.SaveChangesAsync(ct);
        CashOperation operation; BankTransaction bank;
        if (direction == "deposit")
        {
            operation = await FinanceLedger.PostCash(db, cash, x.Date, "expense", x.Amount, FinanceLedger.BankCategory, $"Внесение наличных на счёт {movement.Number}: {description}", "БАНК", userId, ct);
            bank = await FinanceLedger.PostBank(db, account, x.Date, "income", "cash_deposit", x.Amount, $"Внесение наличных {movement.Number}: {description}", userId, null, ct);
        }
        else
        {
            bank = await FinanceLedger.PostBank(db, account, x.Date, "expense", "cash_withdrawal", x.Amount, $"Снятие наличных {movement.Number}: {description}", userId, null, ct);
            operation = await FinanceLedger.PostCash(db, cash, x.Date, "income", x.Amount, FinanceLedger.BankCategory, $"Снятие наличных со счёта {movement.Number}: {description}", "БАНК", userId, ct);
        }
        bank.CashBankMovementId = movement.Id;
        await db.SaveChangesAsync(ct);
        (movement.OperationId, movement.BankTransactionId) = (operation.Id, bank.Id);
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "cash_bank_movement_posted", "cash_bank_movement", movement.Id, new { movement.Number, movement.Direction, movement.Amount, operation.DocumentNumber, bank = bank.Number },
            new AuditScope(CashboxId: cash.Box.Id, ShiftId: cash.Shift.Id, BranchId: cash.Box.BranchId));
        return new FinanceResult<CashBankMovement>(movement, false);
    }, ct);

    /// <summary>Своя транзакция Serializable (или транзакция вызывающего); конфликт сериализации превращается в понятный 409.</summary>
    async Task<T> Serializable<T>(Func<Task<T>> work, CancellationToken ct)
    {
        // Внутри транзакции вызывающего (проведение заявки на платёж) работаем в ней: всё атомарно.
        if (db.Database.CurrentTransaction is not null) return await work();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception ex) when (FindPostgres(ex) is { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
        {
            throw new BusinessException("Операция конфликтует с другой транзакцией. Повторите попытку.", 409);
        }
    }

    internal static PostgresException? FindPostgres(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException) if (ex is PostgresException pg) return pg;
        return null;
    }
}
