using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Погашение задолженности банковской строкой (V10). Вызывается внутри транзакции, где банковская строка и задолженность
/// уже заблокированы (порядок: строка → задолженность, как при сторно). Частичная оплата допустима; переплата задолженности,
/// распределение больше суммы строки и повторный учёт той же строки — нет. Сторно строки снимает погашения (BankingService.Reverse).
/// </summary>
public static class BankAllocations
{
    public static async Task<PaymentAllocation> Allocate(CashDb db, Audit audit, Settlement settlement, BankTransaction bank, decimal amount, Guid actor, CancellationToken ct)
    {
        if (!Money.IsValid(amount)) throw new BusinessException("Некорректная сумма.", 400);
        if (settlement.Status == "cancelled") throw new BusinessException("Задолженность отменена.", 409);
        if (bank.Kind is not ("receipt" or "payment") || bank.ReversalId.HasValue) throw new BusinessException("Погасить долг можно только непосторнированным поступлением или платежом.", 409);
        if (bank.CounterpartyId != settlement.CounterpartyId) throw new BusinessException("Платёж должен принадлежать тому же контрагенту.", 400);
        if (bank.Type != (settlement.Direction == "receivable" ? "income" : "expense")) throw new BusinessException("Направление платежа не соответствует задолженности.", 400);
        if (await db.PaymentAllocations.AnyAsync(a => a.SettlementId == settlement.Id && a.BankTransactionId == bank.Id, ct)) throw new BusinessException("Этот платёж уже учтён в задолженности.", 409);
        var allocated = await db.PaymentAllocations.Where(a => a.BankTransactionId == bank.Id).SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;
        if (settlement.PaidAmount + amount > settlement.TotalAmount || allocated + amount > bank.Amount)
            throw new BusinessException("Сумма платежа превышает остаток задолженности или нераспределённую сумму операции.", 409);
        var allocation = new PaymentAllocation { SettlementId = settlement.Id, BankTransactionId = bank.Id, Amount = amount, CreatedBy = actor };
        settlement.PaidAmount += amount;
        settlement.Status = SettlementRules.StatusFor(settlement.TotalAmount, settlement.PaidAmount);
        db.PaymentAllocations.Add(allocation);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "settlement_payment_allocated", "settlement", settlement.Id, new { allocation.BankTransactionId, allocation.Amount, settlement.PaidAmount, settlement.Status }, new AuditScope(BranchId: settlement.BranchId));
        return allocation;
    }
}
