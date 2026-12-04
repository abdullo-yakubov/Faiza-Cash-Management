using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Деньги в пути: передача между кассами и инкассация на банковский счёт.
public static partial class ApiEndpoints
{
    const string TransitWriters = Admin + "," + Accountant + ",cashier";

    static object TransitView(CashTransit x) => new
    {
        x.Id, x.Number, x.Kind, x.SourceCashboxId, x.TargetCashboxId, x.TargetBankAccountId, x.Amount, x.ReceivedAmount, x.ShortageAmount, x.Status, x.Description,
        x.CourierId, x.DispatchDate, x.ReceiveDate, x.DispatchOperationId, x.ReceiveOperationId, x.ReceiveBankTransactionId, x.ReturnOperationId,
        x.DiscrepancyNote, x.ResolutionNote, x.ReceivedBy, x.ResolvedBy, x.CreatedAt
    };

    /// <summary>Перемещения, которые сотрудник видит: касса-источник или касса-получатель доступна, для инкассации — счёт его филиала.</summary>
    static async Task<IQueryable<CashTransit>> VisibleTransits(HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        var accounts = await (await VisibleAccounts(ctx, db, access)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
        return db.CashTransits.AsNoTracking().Where(t => boxes.Contains(t.SourceCashboxId) || t.TargetCashboxId != null && boxes.Contains(t.TargetCashboxId.Value)
            || t.TargetBankAccountId != null && accounts.Contains(t.TargetBankAccountId.Value));
    }

    static void MapTransits(WebApplication app)
    {
        var g = app.MapGroup("/api/finance/transits");
        g.MapGet("", [Authorize] async (string? status, HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            if (status is not (null or "in_transit" or "received" or "discrepancy" or "resolved" or "returned")) return Results.Problem("Некорректный статус.", statusCode: 400);
            var query = (await VisibleTransits(ctx, db, access)).Where(t => status == null || t.Status == status);
            return await Paged(query.OrderByDescending(t => t.Id), page, pageSize, TransitView);
        });
        g.MapPost("", [Authorize(Roles = TransitWriters)] async (CashTransitInput x, HttpContext ctx, CashDb db, ICashboxAccess access, ICashTransitService transits) =>
        {
            if (x.TargetBankAccountId is { } account) await RequireAccount(account, ctx, db, access);
            var result = await transits.Dispatch(x, ctx.UserId(), ctx.RequestAborted);
            return result.Replayed ? Results.Ok(TransitView(result.Value)) : Results.Created($"/api/finance/transits/{result.Value.Id}", TransitView(result.Value));
        });
        g.MapPost("/{id:long}/receive", [Authorize(Roles = TransitWriters)] async (long id, TransitReceiveInput x, HttpContext ctx, CashDb db, ICashboxAccess access, ICashTransitService transits) =>
        {
            var row = await db.CashTransits.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ctx.RequestAborted);
            if (row is null) return Results.NotFound();
            // Инкассацию на счёт подтверждает бухгалтер филиала счёта (по выписке банка), кассир — только деньги в свою кассу.
            if (row.Kind == "collection")
            {
                if (!ctx.User.IsInRole(Accountant) && !ctx.User.IsInRole(Admin)) return Results.Problem("Инкассацию на счёт подтверждает бухгалтер.", statusCode: 403);
                await RequireAccount(row.TargetBankAccountId!.Value, ctx, db, access);
            }
            return Results.Ok(TransitView(await transits.Receive(id, x, ctx.UserId(), ctx.RequestAborted)));
        });
        g.MapPost("/{id:long}/return", [Authorize(Roles = TransitWriters)] async (long id, TransitNoteInput x, HttpContext ctx, ICashTransitService transits) =>
            Results.Ok(TransitView(await transits.Return(id, x, ctx.UserId(), ctx.RequestAborted))));
        g.MapPost("/{id:long}/resolve", [Authorize(Roles = FinanceWriters)] async (long id, TransitNoteInput x, HttpContext ctx, CashDb db, ICashboxAccess access, ICashTransitService transits) =>
        {
            if (!await (await VisibleTransits(ctx, db, access)).AnyAsync(t => t.Id == id, ctx.RequestAborted)) return Results.NotFound();
            return Results.Ok(TransitView(await transits.Resolve(id, x, ctx.UserId(), ctx.RequestAborted)));
        });

        app.MapGet("/api/finance/reports/transits.csv", [Authorize(Roles = FinanceReaders)] async (DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var rows = await (await VisibleTransits(ctx, db, access)).Where(t => t.DispatchDate >= from && t.DispatchDate <= to).OrderBy(t => t.Id).ToListAsync(ctx.RequestAborted);
            ExportLimit(rows.Count);
            var people = await db.Users.AsNoTracking().Where(u => rows.Select(r => r.CourierId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "report_exported", "cash_transit", null, new { report = "transits", from, to, rows = rows.Count });
            return Csv.File($"transits-{from:yyyyMMdd}-{to:yyyyMMdd}.csv", ["Номер", "Вид", "Дата отправки", "Касса-источник", "Получатель", "Сумма", "Принято", "Недостача", "Статус", "Перевозчик", "Расхождение"],
                rows.Select(r => new object?[] { r.Number, r.Kind, r.DispatchDate, r.SourceCashboxId, r.TargetCashboxId?.ToString() ?? "счёт " + r.TargetBankAccountId, r.Amount, r.ReceivedAmount, r.ShortageAmount, r.Status, people.GetValueOrDefault(r.CourierId), r.DiscrepancyNote }));
        });
    }
}
