using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>Заблокированная для проведения касса: смена за дату, начальный остаток и проведённые строки.</summary>
public sealed record LockedCashbox(Cashbox Box, CashShift Shift, CashboxOpening? Opening, List<PostingItem> Ledger);

/// <summary>Заблокированный банковский счёт с проведёнными строками.</summary>
public sealed record LockedAccount(BankAccount Account, List<PostingItem> Ledger);

/// <summary>
/// Общие шаги проведения V10. Порядок блокировок во всех сценариях: касса → смена → банковские счета (по возрастанию Id).
/// Касса проверяется теми же правилами, что и <see cref="LedgerService"/>: открытая смена за дату документа,
/// неотрицательный остаток на каждую дату, лимит кассы для прихода. Счёт не уходит в минус ни на одну дату.
/// </summary>
public static class FinanceLedger
{
    public const string BankCategory = "Банковские операции", TransitCategory = "Деньги в пути";
    const decimal MaxBalance = 9999999999999999.99m;

    public static async Task<LockedCashbox> LockCashbox(CashDb db, long cashboxId, DateOnly date, CancellationToken ct)
    {
        var box = await db.Cashboxes.FromSqlInterpolated($"SELECT * FROM \"Cashboxes\" WHERE \"Id\"={cashboxId} FOR UPDATE").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Касса не найдена.", 404);
        if (!box.Active) throw new BusinessException("Касса неактивна", 409);
        var opening = await db.Openings.SingleOrDefaultAsync(x => x.CashboxId == box.Id, ct);
        if (opening is not null && date < opening.Date) throw new BusinessException("Дата раньше начала учёта кассы.", 400);
        var shift = await db.Shifts.FromSqlInterpolated($"SELECT * FROM \"Shifts\" WHERE \"CashboxId\"={box.Id} AND \"Date\"={date} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (shift is null || shift.Status != "open") throw new BusinessException("Откройте кассовую смену за дату документа.", 409);
        var ledger = await db.Operations.Where(x => x.CashboxId == box.Id && x.Status == "posted")
            .Select(x => new PostingItem(x.Date, x.PostingSeq, x.Type, x.Amount)).ToListAsync(ct);
        return new LockedCashbox(box, shift, opening, ledger);
    }

    /// <summary>Создаёт проведённый кассовый документ (ПКО/РКО) внутри текущей транзакции.</summary>
    public static async Task<CashOperation> PostCash(CashDb db, LockedCashbox cash, DateOnly date, string type, decimal amount, string categoryName,
        string description, string prefix, Guid userId, CancellationToken ct)
    {
        var opening = cash.Opening?.Amount ?? 0m;
        var seq = (cash.Ledger.Max(x => x.PostingSeq) ?? 0) + 1;
        var balance = BalanceRules.BalanceAt(opening, cash.Ledger, date);
        if (type == "expense" && (balance < amount || !BalanceRules.CanPost(opening, cash.Ledger, new(date, seq, type, amount))))
            throw new BusinessException("В кассе недостаточно денег.", 409);
        if (type == "income" && (cash.Box.BalanceLimit is { } limit && balance + amount > limit || balance + amount > MaxBalance))
            throw new BusinessException("Операция превышает лимит кассы.", 409);
        var counter = await db.Sequences.SingleOrDefaultAsync(s => s.CashboxId == cash.Box.Id && s.Type == type && s.Year == date.Year, ct);
        if (counter is null) { counter = new DocumentSequence { CashboxId = cash.Box.Id, Type = type, Year = (short)date.Year }; db.Sequences.Add(counter); }
        counter.LastNumber++;
        var operation = new CashOperation
        {
            CashboxId = cash.Box.Id, Date = date, Type = type, Status = "posted", Amount = amount, Description = description,
            CategoryId = await DocumentSupport.SystemCategoryId(db, type, categoryName, ct),
            DocumentNumber = $"{prefix}-{(type == "income" ? "ПКО" : "РКО")}-{cash.Box.Code}-{date.Year}-{counter.LastNumber:D6}",
            PostingSeq = seq, ShiftId = cash.Shift.Id, RequestKey = Guid.NewGuid(), CreatedBy = userId, PostedBy = userId, PostedAt = DateTime.UtcNow
        };
        await DocumentSupport.CaptureSnapshot(db, operation, ct);
        db.Operations.Add(operation);
        cash.Ledger.Add(new PostingItem(date, seq, type, amount));
        return operation;
    }

    public static async Task<List<LockedAccount>> LockAccounts(CashDb db, IEnumerable<long> ids, CancellationToken ct)
    {
        var sorted = ids.Distinct().OrderBy(x => x).ToArray();
        var result = new List<LockedAccount>();
        foreach (var id in sorted)
        {
            var account = await db.BankAccounts.FromSqlInterpolated($"SELECT * FROM \"BankAccounts\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct)
                ?? throw new BusinessException("Банковский счёт не найден.", 404);
            var ledger = await db.BankTransactions.Where(x => x.BankAccountId == id)
                .Select(x => new PostingItem(x.Date, x.PostingSeq, x.Type, x.Amount)).ToListAsync(ct);
            result.Add(new LockedAccount(account, ledger));
        }
        return result;
    }

    /// <summary>Создаёт проведённую банковскую строку. Номер BNK-год-000001 выдаётся атомарным счётчиком.</summary>
    public static async Task<BankTransaction> PostBank(CashDb db, LockedAccount locked, DateOnly date, string type, string kind, decimal amount,
        string description, Guid userId, Guid? requestKey, CancellationToken ct)
    {
        var account = locked.Account;
        if (!account.Active) throw new BusinessException("Банковский счёт закрыт.", 409);
        if (date < account.OpeningDate) throw new BusinessException("Дата раньше начального остатка счёта.", 400);
        if (date > BusinessClock.Today) throw new BusinessException("Будущая дата недопустима", 400);
        var seq = (locked.Ledger.Max(x => x.PostingSeq) ?? 0) + 1;
        var balance = BalanceRules.BalanceAt(account.OpeningBalance, locked.Ledger, date);
        if (type == "expense" && (balance < amount || !BalanceRules.CanPost(account.OpeningBalance, locked.Ledger, new(date, seq, type, amount))))
            throw new BusinessException("На банковском счёте недостаточно средств.", 409);
        if (type == "income" && balance + amount > MaxBalance) throw new BusinessException("Остаток счёта превышает допустимое значение.", 409);
        var row = new BankTransaction
        {
            BankAccountId = account.Id, Date = date, Type = type, Kind = kind, Amount = amount, Description = description,
            Number = $"BNK-{date.Year}-{await Numbers.Next(db, "bank", date.Year, ct):D6}", PostingSeq = seq,
            RequestKey = requestKey ?? Guid.NewGuid(), CreatedBy = userId
        };
        db.BankTransactions.Add(row);
        locked.Ledger.Add(new PostingItem(date, seq, type, amount));
        return row;
    }

    public static string Text(string? value, int max, string error)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > max || text.Contains('\0')) throw new BusinessException(error, 400);
        return text;
    }
}
