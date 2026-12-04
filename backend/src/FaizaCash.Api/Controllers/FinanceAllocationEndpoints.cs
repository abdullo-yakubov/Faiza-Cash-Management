using FaizaCash.Application;
using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

// Погашение задолженности банковской строкой (V10): поступление гасит дебиторку, списание — кредиторку.
// Порядок блокировок как при сторно банковской операции: банковская строка → задолженность. Частичная оплата допустима,
// переплата и повторный учёт той же строки — нет. Сторно строки снимает её погашения (BankingService.Reverse).
public static partial class ApiEndpoints
{
    static void MapBankAllocations(WebApplication app)
    {
        app.MapPost("/api/settlements/{id:long}/allocate-bank", [Authorize(Roles = FinanceWriters)] async (long id, BankAllocationInput x, HttpContext ctx, CashDb db, Audit audit, ICashboxAccess access) =>
        {
            if (!Money.IsValid(x.Amount)) return Results.Problem("Некорректная сумма.", statusCode: 400);
            var accountId = await db.BankTransactions.Where(t => t.Id == x.BankTransactionId).Select(t => (long?)t.BankAccountId).SingleOrDefaultAsync(ctx.RequestAborted);
            if (accountId is null) return Results.Problem("Банковская строка не найдена.", statusCode: 400);
            await RequireAccount(accountId.Value, ctx, db, access);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var bank = await db.BankTransactions.FromSqlInterpolated($"SELECT * FROM \"BankTransactions\" WHERE \"Id\"={x.BankTransactionId} FOR UPDATE").SingleAsync(ctx.RequestAborted);
            var settlement = await LockSettlement(db, id, ctx, access);
            if (settlement is null) return Results.NotFound();
            if (settlement.Status == "cancelled") return Results.Problem("Задолженность отменена.", statusCode: 409);
            if (bank.Kind is not ("receipt" or "payment") || bank.ReversalId.HasValue) return Results.Problem("Погасить долг можно только непосторнированным поступлением или платежом.", statusCode: 409);
            if (bank.CounterpartyId != settlement.CounterpartyId) return Results.Problem("Платёж должен принадлежать тому же контрагенту.", statusCode: 400);
            var expected = settlement.Direction == "receivable" ? "income" : "expense";
            if (bank.Type != expected) return Results.Problem("Направление платежа не соответствует задолженности.", statusCode: 400);
            if (await db.PaymentAllocations.AnyAsync(a => a.SettlementId == id && a.BankTransactionId == bank.Id, ctx.RequestAborted)) return Results.Problem("Этот платёж уже учтён в задолженности.", statusCode: 409);
            var allocated = await db.PaymentAllocations.Where(a => a.BankTransactionId == bank.Id).SumAsync(a => (decimal?)a.Amount, ctx.RequestAborted) ?? 0m;
            if (settlement.PaidAmount + x.Amount > settlement.TotalAmount || allocated + x.Amount > bank.Amount)
                return Results.Problem("Сумма платежа превышает остаток задолженности или нераспределённую сумму операции.", statusCode: 409);
            var allocation = new PaymentAllocation { SettlementId = id, BankTransactionId = bank.Id, Amount = x.Amount, CreatedBy = ctx.UserId() };
            settlement.PaidAmount += x.Amount;
            settlement.Status = SettlementRules.StatusFor(settlement.TotalAmount, settlement.PaidAmount);
            db.PaymentAllocations.Add(allocation);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "settlement_payment_allocated", "settlement", id, new { allocation.BankTransactionId, allocation.Amount, settlement.PaidAmount, settlement.Status }, new AuditScope(BranchId: settlement.BranchId));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { settlement.Id, settlement.TotalAmount, settlement.PaidAmount, remaining = settlement.TotalAmount - settlement.PaidAmount, settlement.Status });
        });
    }
}
