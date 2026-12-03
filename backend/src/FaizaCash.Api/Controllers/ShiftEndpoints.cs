using FaizaCash.Application;
using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

// Порядок блокировок совпадает с проведением документов: сначала касса, затем смена.
public static partial class ApiEndpoints
{
    private const string ShiftRoles = Admin + "," + Accountant + ",cashier";

    static void MapShift(WebApplication app, IConfiguration configuration)
    {
        app.MapGet("/api/shifts", [Authorize] async (long cashboxId, DateOnly? date, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            await access.Require(ctx.UserId(), cashboxId, ctx.RequestAborted);
            var query = db.Shifts.AsNoTracking().Where(x => x.CashboxId == cashboxId && (!date.HasValue || x.Date == date));
            return Results.Ok(await query.OrderByDescending(x => x.Date).Take(30).ToListAsync(ctx.RequestAborted));
        });

        app.MapPost("/api/shifts/open", [Authorize(Roles = ShiftRoles)] async (ShiftOpenInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            await access.Require(ctx.UserId(), x.CashboxId, ct);
            if (!Money.IsValidBalance(x.OpeningBalance) || x.Date.Year < 2000 || x.Date > Local.Today)
                return Results.Problem("Проверьте дату и сумму при открытии смены.", statusCode: 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var box = await LockCashbox(db, x.CashboxId, ct);
            if (box is null || !box.Active) return Results.NotFound();
            if (await db.Openings.AnyAsync(o => o.CashboxId == x.CashboxId && o.Date > x.Date, ct))
                return Results.Problem("Дата раньше начала учёта", statusCode: 409);
            if (await db.Shifts.AnyAsync(s => s.CashboxId == x.CashboxId && (s.Status == "open" || s.Date == x.Date), ct))
                return Results.Problem("Смена за этот день уже существует или другая смена ещё открыта.", statusCode: 409);
            var expected = await balances.StartOfDayAsync(x.CashboxId, x.Date, ct);
            if (x.OpeningBalance != expected)
                return Results.Problem("Сумма при открытии не совпадает с остатком по документам. Пересчитайте деньги или обратитесь к бухгалтеру.", statusCode: 409,
                    extensions: new Dictionary<string, object?> { ["code"] = "opening_mismatch", ["expected"] = expected });
            var shift = new CashShift { CashboxId = x.CashboxId, Date = x.Date, OpeningBalance = x.OpeningBalance, OpenedBy = ctx.UserId() };
            db.Shifts.Add(shift);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "shift_opened", "shift", shift.Id, new { shift.CashboxId, shift.Date, shift.OpeningBalance });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/shifts/{shift.Id}", shift);
        });

        app.MapPost("/api/shifts/{id:long}/close", [Authorize(Roles = ShiftRoles)] async (long id, ShiftCloseInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBalanceService balances, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            var note = x.Note?.Trim();
            if (!Money.IsValidBalance(x.ClosingBalance) || note?.Length > 500 || note?.Contains('\0') == true)
                return Results.Problem("Проверьте фактическую сумму и пояснение.", statusCode: 400);
            var cashboxId = await db.Shifts.Where(s => s.Id == id).Select(s => (long?)s.CashboxId).SingleOrDefaultAsync(ct);
            if (cashboxId is null) return Results.NotFound();
            await access.Require(ctx.UserId(), cashboxId.Value, ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await LockCashbox(db, cashboxId.Value, ct);
            var shift = await db.Shifts.FromSqlInterpolated($"SELECT * FROM \"Shifts\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ct);
            if (!ShiftRules.CanClose(shift.Status, shift.OpeningBalance, x.ClosingBalance))
                return Results.Problem("Смена уже закрыта.", statusCode: 409);
            var expected = await balances.AtAsync(shift.CashboxId, shift.Date, ct);
            var difference = ShiftRules.ClosingDifference(expected, x.ClosingBalance);
            if (difference != 0 && string.IsNullOrEmpty(note))
                return Results.Problem("Фактическая сумма расходится с остатком по документам. Укажите причину расхождения.", statusCode: 409,
                    extensions: new Dictionary<string, object?> { ["code"] = "closing_mismatch", ["expected"] = expected, ["difference"] = difference });
            (shift.ClosingBalance, shift.ClosingDifference, shift.ClosingNote) = (x.ClosingBalance, difference, string.IsNullOrEmpty(note) ? null : note);
            (shift.Status, shift.ClosedBy, shift.ClosedAt) = ("closed", ctx.UserId(), DateTime.UtcNow);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "shift_closed", "shift", id, new { shift.CashboxId, shift.Date, expected, shift.ClosingBalance, difference, note });
            await tx.CommitAsync(ct);
            return Results.Ok(shift);
        });
    }
}
