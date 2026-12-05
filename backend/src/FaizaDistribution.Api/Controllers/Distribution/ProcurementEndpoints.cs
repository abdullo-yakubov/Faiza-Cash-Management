using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services.Distribution;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Закупки: заказ поставщику → заказан → приёмка (частичная) с проводкой склада и кредиторской задолженностью.
// Бизнес-правила и транзакции — в ProcurementService; здесь только права, филиалы и HTTP-ответы.
public static partial class DistributionApi
{
    private static void MapProcurement(RouteGroupBuilder api)
    {
        api.MapGet("/purchase-orders", async (string? status, HttpContext ctx, CashDb db) =>
        {
            var warehouses = VisibleWarehouses(db, await Branches(ctx, db)).Select(x => x.Id);
            var query = db.PurchaseOrders.AsNoTracking().Where(x => warehouses.Contains(x.WarehouseId));
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
            return Results.Ok(await query.OrderByDescending(x => x.Id).Take(500).Select(x => new
            {
                x.Id, x.Number, x.SupplierId, supplier = x.Supplier.Name, x.WarehouseId, x.OrderDate, x.ExpectedDate, x.Status,
                lines = x.Lines.Select(l => new { l.Id, l.ProductId, product = l.Product.Name, l.OrderedQuantity, l.ReceivedQuantity, l.UnitPrice })
            }).ToListAsync(ctx.RequestAborted));
        }).RequireAuthorization(p => p.RequireRole(ProcurementReaders.Split(',')));

        api.MapPost("/purchase-orders", async (PurchaseOrderInput input, HttpContext ctx, CashDb db, ProcurementService procurement) =>
        {
            var (order, created) = await procurement.Create(input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/purchase-orders/{order.Id}", ProcurementService.View(order)) : Results.Ok(ProcurementService.View(order));
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/order", async (long id, HttpContext ctx, CashDb db, ProcurementService procurement) =>
            Results.Ok(ProcurementService.View(await procurement.MarkOrdered(id, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/cancel", async (long id, CancelInput input, HttpContext ctx, CashDb db, ProcurementService procurement) =>
            Results.Ok(ProcurementService.View(await procurement.Cancel(id, input.Reason, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/receive", async (long id, PurchaseReceiptInput input, HttpContext ctx, CashDb db, ProcurementService procurement) =>
        {
            var result = await procurement.Receive(id, input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return Results.Ok(new { result.Order.Id, result.Order.Number, result.Order.Status, stockDocumentId = result.StockDocumentId, settlementId = result.SettlementId, replayed = result.Replayed });
        }).RequireAuthorization(p => p.RequireRole(StockWriters.Split(',')));
    }
}
