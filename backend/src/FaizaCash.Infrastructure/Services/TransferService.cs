using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Межкассовый перевод в одной транзакции Serializable: блокировка обеих касс и смен (по возрастанию Id, без взаимоблокировок),
/// проверка остатка на каждую дату и лимита получателя, два проведённых документа (РКО и ПКО), аудит.
/// </summary>
public sealed class TransferService(CashDb db, Audit audit, ICashboxAccess access) : ITransferService
{
    const string CategoryName = "Межкассовые переводы";
    const decimal MaxBalance = 9999999999999999.99m;

    public async Task<TransferResult> Create(CashTransferInput x, Guid userId, CancellationToken ct = default)
    {
        var description = x.Description?.Trim();
        if (x.SourceCashboxId == x.TargetCashboxId || !Money.IsValid(x.Amount) || x.Date == DateOnly.MinValue || x.Date > BusinessClock.Today
            || x.RequestKey == Guid.Empty || string.IsNullOrWhiteSpace(description) || description.Length > 500 || description.Contains('\0'))
            throw new BusinessException("Некорректные данные перевода.", 400);
        await access.Require(userId, x.SourceCashboxId, ct);
        await access.Require(userId, x.TargetCashboxId, ct);

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var existing = await db.Transfers.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == userId && t.RequestKey == x.RequestKey, ct);
        if (existing is not null)
        {
            if (existing.SourceCashboxId != x.SourceCashboxId || existing.TargetCashboxId != x.TargetCashboxId || existing.Date != x.Date || existing.Amount != x.Amount || existing.Description != description)
                throw new BusinessException("Ключ уже использован для другого запроса.", 409);
            return new TransferResult(existing, Replayed: true);
        }

        var ids = new[] { x.SourceCashboxId, x.TargetCashboxId }.OrderBy(id => id).ToArray();
        var boxes = await db.Cashboxes.FromSqlInterpolated($"SELECT * FROM \"Cashboxes\" WHERE \"Id\" IN ({ids[0]},{ids[1]}) ORDER BY \"Id\" FOR UPDATE").ToListAsync(ct);
        var source = boxes.SingleOrDefault(b => b.Id == x.SourceCashboxId);
        var target = boxes.SingleOrDefault(b => b.Id == x.TargetCashboxId);
        if (source is null || target is null || !source.Active || !target.Active) throw new BusinessException("Касса не найдена.", 404);

        var openings = await db.Openings.Where(o => ids.Contains(o.CashboxId)).ToDictionaryAsync(o => o.CashboxId, o => o, ct);
        openings.TryGetValue(source.Id, out var sourceOpening);
        openings.TryGetValue(target.Id, out var targetOpening);
        if (sourceOpening is not null && x.Date < sourceOpening.Date || targetOpening is not null && x.Date < targetOpening.Date)
            throw new BusinessException("Дата перевода раньше начального остатка кассы.", 400);

        var shifts = await db.Shifts.FromSqlInterpolated($"SELECT * FROM \"Shifts\" WHERE \"CashboxId\" IN ({ids[0]},{ids[1]}) AND \"Date\"={x.Date} ORDER BY \"CashboxId\" FOR UPDATE").ToListAsync(ct);
        var sourceShift = shifts.SingleOrDefault(s => s.CashboxId == source.Id);
        var targetShift = shifts.SingleOrDefault(s => s.CashboxId == target.Id);
        if (sourceShift is null || sourceShift.Status != "open" || targetShift is null || targetShift.Status != "open")
            throw new BusinessException("Откройте смену за дату перевода в обеих кассах.", 409);

        var ledger = await db.Operations.Where(o => ids.Contains(o.CashboxId) && o.Status == "posted")
            .Select(o => new { o.CashboxId, Item = new PostingItem(o.Date, o.PostingSeq, o.Type, o.Amount) }).ToListAsync(ct);
        var sourceLedger = ledger.Where(l => l.CashboxId == source.Id).Select(l => l.Item).ToArray();
        var targetLedger = ledger.Where(l => l.CashboxId == target.Id).Select(l => l.Item).ToArray();
        var sourceOpeningAmount = sourceOpening?.Amount ?? 0m;
        var targetOpeningAmount = targetOpening?.Amount ?? 0m;
        var sourceSeq = (sourceLedger.Max(o => o.PostingSeq) ?? 0) + 1;
        var targetSeq = (targetLedger.Max(o => o.PostingSeq) ?? 0) + 1;
        var sourceBalance = BalanceRules.BalanceAt(sourceOpeningAmount, sourceLedger, x.Date);
        var targetBalance = BalanceRules.BalanceAt(targetOpeningAmount, targetLedger, x.Date);
        if (sourceBalance < x.Amount || !BalanceRules.CanPost(sourceOpeningAmount, sourceLedger, new(x.Date, sourceSeq, "expense", x.Amount)))
            throw new BusinessException("В кассе-отправителе недостаточно денег.", 409);
        if (target.BalanceLimit.HasValue && targetBalance + x.Amount > target.BalanceLimit.Value || targetBalance + x.Amount > MaxBalance)
            throw new BusinessException("Перевод превышает лимит кассы-получателя.", 409);

        var expenseCategoryId = await DocumentSupport.SystemCategoryId(db, "expense", CategoryName, ct);
        var incomeCategoryId = await DocumentSupport.SystemCategoryId(db, "income", CategoryName, ct);
        var transfer = new CashTransfer
        {
            SourceCashboxId = source.Id, TargetCashboxId = target.Id, Date = x.Date, Amount = x.Amount, Description = description,
            RequestKey = x.RequestKey, CreatedBy = userId, Number = await Numbers.Transfer(db, x.Date, ct)
        };
        db.Transfers.Add(transfer);
        await db.SaveChangesAsync(ct);

        var year = (short)x.Date.Year;
        var sourceNumber = await NextNumber(source.Id, "expense", year, ct);
        var targetNumber = await NextNumber(target.Id, "income", year, ct);
        var sourceOp = Posted(source, sourceShift, transfer, "expense", expenseCategoryId, sourceSeq, $"ПЕРЕВОД-РКО-{source.Code}-{year}-{sourceNumber:D6}", userId);
        var targetOp = Posted(target, targetShift, transfer, "income", incomeCategoryId, targetSeq, $"ПЕРЕВОД-ПКО-{target.Code}-{year}-{targetNumber:D6}", userId);
        await DocumentSupport.CaptureSnapshot(db, sourceOp, ct);
        await DocumentSupport.CaptureSnapshot(db, targetOp, ct);
        db.Operations.AddRange(sourceOp, targetOp);
        await db.SaveChangesAsync(ct);

        transfer.SourceOperationId = sourceOp.Id;
        transfer.TargetOperationId = targetOp.Id;
        await db.SaveChangesAsync(ct);
        await audit.Add(userId, "cash_transfer_posted", "cash_transfer", transfer.Id,
            new { transfer.Number, transfer.SourceCashboxId, transfer.TargetCashboxId, transfer.Amount },
            new AuditScope(CashboxId: transfer.SourceCashboxId, ShiftId: sourceShift.Id));
        await tx.CommitAsync(ct);
        return new TransferResult(transfer, Replayed: false);
    }

    async Task<int> NextNumber(long cashboxId, string type, short year, CancellationToken ct)
    {
        var counter = await db.Sequences.SingleOrDefaultAsync(s => s.CashboxId == cashboxId && s.Type == type && s.Year == year, ct);
        if (counter is null)
        {
            counter = new DocumentSequence { CashboxId = cashboxId, Type = type, Year = year };
            db.Sequences.Add(counter);
        }
        counter.LastNumber++;
        return counter.LastNumber;
    }

    static CashOperation Posted(Cashbox box, CashShift shift, CashTransfer transfer, string type, long categoryId, long seq, string number, Guid userId) => new()
    {
        CashboxId = box.Id, Date = transfer.Date, Type = type, Status = "posted", Amount = transfer.Amount,
        Description = "Межкассовый перевод: " + transfer.Description, CategoryId = categoryId, DocumentNumber = number,
        PostingSeq = seq, ShiftId = shift.Id, TransferId = transfer.Id, RequestKey = Guid.NewGuid(),
        CreatedBy = userId, PostedBy = userId, PostedAt = DateTime.UtcNow
    };
}
