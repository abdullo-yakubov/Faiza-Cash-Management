using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Задолженности из документов продаж и закупок (контракт с агентом 03). Работает в транзакции вызывающего;
/// повтор с тем же документом-источником возвращает ту же задолженность, а уникальный индекс защищает от гонки.
/// </summary>
public sealed partial class SettlementService(CashDb db, Audit audit) : ISettlementService
{
    public Task<long> CreateReceivable(SettlementSource source, CancellationToken ct = default) => Create(source, "receivable", ct);
    public Task<long> CreatePayable(SettlementSource source, CancellationToken ct = default) => Create(source, "payable", ct);

    public static string BasisFor(string documentType) => documentType switch
    {
        "shipment" or "goods_receipt" => "delivery",
        "supplier_return" or "customer_return" => "return",
        "external" => "manual",
        _ => throw new BusinessException("Неизвестный тип документа-источника.", 400)
    };

    async Task<long> Create(SettlementSource s, string direction, CancellationToken ct)
    {
        var basis = BasisFor(s.SourceDocumentType);
        var reference = s.SourceNumber?.Trim();
        if (!SourcePattern().IsMatch(s.SourceModule ?? "") || s.SourceDocumentId <= 0 || !Money.IsValid(s.Amount) || string.IsNullOrEmpty(reference) || reference.Length > 120
            || reference.Contains('\0') || s.Actor == Guid.Empty || s.DueDate < BusinessClock.Today.AddYears(-20) || s.DueDate > BusinessClock.Today.AddYears(50))
            throw new BusinessException("Проверьте документ-источник, сумму и срок задолженности.", 400);
        return await InTransaction(async () =>
        {
            var saved = await db.Settlements.AsNoTracking().SingleOrDefaultAsync(x => x.SourceModule == s.SourceModule && x.SourceDocumentType == s.SourceDocumentType && x.SourceDocumentId == s.SourceDocumentId, ct);
            if (saved is not null)
                return saved.Direction == direction && saved.CounterpartyId == s.CounterpartyId && saved.TotalAmount == s.Amount && saved.DueDate == s.DueDate && saved.BranchId == s.BranchId
                    ? saved.Id : throw new BusinessException("Документ-источник уже создал другую задолженность.", 409);
            var party = await db.Counterparties.AsNoTracking().SingleOrDefaultAsync(c => c.Id == s.CounterpartyId && c.Active, ct) ?? throw new BusinessException("Контрагент не найден.", 400);
            if (s.BranchId.HasValue && !await db.Branches.AnyAsync(b => b.Id == s.BranchId && b.Active, ct)) throw new BusinessException("Филиал не найден.", 400);
            var settlement = new Settlement
            {
                CounterpartyId = party.Id, CounterpartyNameSnapshot = party.Name, Direction = direction, BasisType = basis, BasisReference = reference, TotalAmount = s.Amount,
                DueDate = s.DueDate, BranchId = s.BranchId, CreatedBy = s.Actor, SourceModule = s.SourceModule, SourceDocumentType = s.SourceDocumentType, SourceDocumentId = s.SourceDocumentId
            };
            db.Settlements.Add(settlement);
            await db.SaveChangesAsync(ct);
            await audit.Add(s.Actor, "settlement_created_from_source", "settlement", settlement.Id, new { s.SourceModule, s.SourceDocumentType, s.SourceDocumentId, direction, s.Amount }, new AuditScope(BranchId: s.BranchId));
            return settlement.Id;
        }, ct);
    }

    public async Task CancelBySource(string sourceModule, string sourceDocumentType, long sourceDocumentId, string reason, Guid actor, CancellationToken ct = default)
    {
        var text = FinanceLedger.Text(reason, 500, "Укажите причину отмены (до 500 символов).");
        await InTransaction(async () =>
        {
            var id = await db.Settlements.Where(x => x.SourceModule == sourceModule && x.SourceDocumentType == sourceDocumentType && x.SourceDocumentId == sourceDocumentId)
                .Select(x => (long?)x.Id).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Задолженность документа-источника не найдена.", 404);
            var settlement = await db.Settlements.FromSqlInterpolated($"SELECT * FROM \"Settlements\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ct);
            if (settlement.Status == "cancelled") return 0;
            if (settlement.PaidAmount != 0) throw new BusinessException("По задолженности есть платежи. Сначала сторнируйте платежи.", 409);
            (settlement.Status, settlement.CancelReason, settlement.CancelledAt, settlement.CancelledBy) = ("cancelled", text, DateTime.UtcNow, actor);
            await db.SaveChangesAsync(ct);
            await audit.Add(actor, "settlement_cancelled", "settlement", id, new { reason = text, sourceModule, sourceDocumentType, sourceDocumentId });
            return 0;
        }, ct);
    }

    async Task<T> InTransaction<T>(Func<Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var result = await work();
        await tx.CommitAsync(ct);
        return result;
    }

    [GeneratedRegex("^[a-z0-9_:-]{1,40}$")]
    private static partial Regex SourcePattern();
}
