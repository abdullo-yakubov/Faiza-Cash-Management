using FaizaCash.Application;
using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

// Начальный остаток вводит администратор один раз, до первой смены и первого проведённого документа.
// Повторная установка изменила бы прошлые остатки, поэтому ошибка исправляется кассовым документом.
public static partial class ApiEndpoints
{
    static void MapOpening(WebApplication app)
    {
        app.MapGet("/api/cashboxes/{id:long}/opening", [Authorize] async (long id, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            await access.Require(ctx.UserId(), id, ctx.RequestAborted);
            var row = await db.Openings.AsNoTracking().SingleOrDefaultAsync(x => x.CashboxId == id, ctx.RequestAborted);
            return Results.Ok(new { cashboxId = id, date = row?.Date, amount = row?.Amount, locked = row is not null || await AccountingStarted(db, id, ctx.RequestAborted) });
        });

        app.MapPut("/api/cashboxes/{id:long}/opening", [Authorize(Roles = Admin)] async (long id, CashboxOpeningInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            await access.Require(ctx.UserId(), id, ct);
            if (!Money.IsValidBalance(x.Amount) || x.Date.Year < 2000 || x.Date > Local.Today)
                return Results.Problem("Проверьте дату и сумму начального остатка.", statusCode: 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var box = await LockCashbox(db, id, ct);
            if (box is null) return Results.NotFound();
            if (!box.Active) return Results.Problem("Касса неактивна", statusCode: 409);
            if (box.BalanceLimit < x.Amount) return Results.Problem("Начальный остаток превышает лимит кассы.", statusCode: 409);
            if (await AccountingStarted(db, id, ct))
                return Results.Problem("Начальный остаток нельзя изменить после открытия первой смены или проведения документа.", statusCode: 409);
            if (await db.Openings.AnyAsync(o => o.CashboxId == id, ct))
                return Results.Problem("Начальный остаток уже задан. Исправьте ошибку кассовым документом.", statusCode: 409);
            var row = new CashboxOpening { CashboxId = id, Date = x.Date, Amount = x.Amount, CreatedBy = ctx.UserId() };
            db.Openings.Add(row);
            await audit.Add(ctx.UserId(), "cashbox_opening_set", "cashbox", id, new { row.Date, row.Amount });
            await tx.CommitAsync(ct);
            return Results.Ok(new { cashboxId = id, date = row.Date, amount = row.Amount, locked = true });
        });
    }

    private static Task<Cashbox?> LockCashbox(CashDb db, long id, CancellationToken ct) =>
        db.Cashboxes.FromSqlInterpolated($"SELECT * FROM \"Cashboxes\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct);

    private static async Task<bool> AccountingStarted(CashDb db, long id, CancellationToken ct) =>
        await db.Shifts.AnyAsync(x => x.CashboxId == id, ct) || await db.Operations.AnyAsync(x => x.CashboxId == id && x.Status == "posted", ct);
}
