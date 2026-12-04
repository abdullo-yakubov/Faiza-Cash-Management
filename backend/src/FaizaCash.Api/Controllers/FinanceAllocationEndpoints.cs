using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Погашение задолженности банковской строкой (V10): поступление гасит дебиторку, списание — кредиторку.
// Правила — в BankAllocations; здесь доступ к счёту и филиалу задолженности, блокировки и транзакция.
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
            await BankAllocations.Allocate(db, audit, settlement, bank, x.Amount, ctx.UserId(), ctx.RequestAborted);
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { settlement.Id, settlement.TotalAmount, settlement.PaidAmount, remaining = settlement.TotalAmount - settlement.PaidAmount, settlement.Status });
        });
    }
}
