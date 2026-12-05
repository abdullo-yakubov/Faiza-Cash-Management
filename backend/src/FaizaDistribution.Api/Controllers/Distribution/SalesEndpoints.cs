using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services.Distribution;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Продажи V10 (Agent 02): заказы клиентов, резерв, отгрузки, доставка и возвраты. Правила — в SalesService.
public static partial class DistributionApi
{
    private static void MapSales(RouteGroupBuilder api)
    {

        api.MapGet("/sales-orders", async (string? status, long? customerId, HttpContext ctx, CashDb db, int page = 1, int pageSize = 50) =>
        {
            var warehouses = VisibleWarehouses(db, await Branches(ctx, db)).Select(w => w.Id);
            var query = db.SalesOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => warehouses.Contains(o.WarehouseId) && (status == null || o.Status == status) && (customerId == null || o.CustomerId == customerId));
            if (OwnOrdersOnly(ctx) is { } rep) query = query.Where(o => o.RepresentativeId == rep || o.CreatedBy == rep);
            (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
            var total = await query.CountAsync(ctx.RequestAborted);
            var rows = await query.OrderByDescending(o => o.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { page, pageSize, total, items = rows.Select(SalesService.View) });
        }).RequireAuthorization(p => p.RequireRole(SalesReaders.Split(',')));

        api.MapGet("/sales-orders/{id:long}", async (long id, HttpContext ctx, CashDb db) =>
        {
            var warehouses = VisibleWarehouses(db, await Branches(ctx, db)).Select(w => w.Id);
            var rep = OwnOrdersOnly(ctx);
            var order = await db.SalesOrders.AsNoTracking().Include(o => o.Lines)
                .SingleOrDefaultAsync(o => o.Id == id && warehouses.Contains(o.WarehouseId) && (rep == null || o.RepresentativeId == rep || o.CreatedBy == rep), ctx.RequestAborted);
            if (order is null) return Results.NotFound();
            var shipments = await db.Shipments.AsNoTracking().Include(s => s.Lines).Where(s => s.SalesOrderId == id).OrderBy(s => s.Id).ToListAsync(ctx.RequestAborted);
            var lineIds = order.Lines.Select(l => l.Id).ToArray();
            var reservations = await db.StockReservations.AsNoTracking().Where(r => lineIds.Contains(r.SalesOrderLineId) && r.Status == "active")
                .Select(r => new { r.Id, r.SalesOrderLineId, r.StockBalance.LotId, lot = r.StockBalance.Lot.LotNumber, r.StockBalance.Lot.ExpiryDate, r.StockBalance.LocationId, remaining = r.Quantity - r.ConsumedQuantity })
                .ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { order = SalesService.View(order), reservations, shipments = shipments.Select(SalesService.View) });
        }).RequireAuthorization(p => p.RequireRole(SalesReaders.Split(',')));

        api.MapPost("/sales-orders", async (SalesOrderInput input, HttpContext ctx, CashDb db, SalesService sales) =>
        {
            // Торговый представитель оформляет заказ только на себя.
            if (OwnOrdersOnly(ctx) is { } rep) input = input with { RepresentativeId = rep };
            var (order, created) = await sales.Create(input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/sales-orders/{order.Id}", SalesService.View(order)) : Results.Ok(SalesService.View(order));
        }).RequireAuthorization(p => p.RequireRole(SalesWriters.Split(',')));

        api.MapPost("/sales-orders/{id:long}/{action:regex(^(confirm|reserve|release|cancel|close)$)}", async (long id, string action, SalesOrderActionInput input, HttpContext ctx, CashDb db, SalesService sales) =>
        {
            var (actor, branches, ct) = (ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            if (OwnOrdersOnly(ctx) is { } rep && !await db.SalesOrders.AnyAsync(o => o.Id == id && (o.RepresentativeId == rep || o.CreatedBy == rep), ct)) return Results.NotFound();
            var order = action switch
            {
                "confirm" => await sales.Confirm(id, input.ExpectedVersion, actor, branches, ct),
                "reserve" => await sales.Reserve(id, input.ExpectedVersion, actor, branches, Local.Today, ct),
                "release" => await sales.Release(id, input.ExpectedVersion, actor, branches, ct),
                "cancel" => await sales.Cancel(id, input.ExpectedVersion, input.Reason, actor, branches, ct),
                _ => await sales.Close(id, input.ExpectedVersion, input.Reason, actor, branches, ct)
            };
            return Results.Ok(SalesService.View(order));
        }).RequireAuthorization(p => p.RequireRole(SalesWriters.Split(',')));

        api.MapPost("/sales-orders/{id:long}/shipments", async (long id, ShipmentInput input, HttpContext ctx, CashDb db, SalesService sales) =>
        {
            var (shipment, created) = await sales.Ship(id, input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/shipments/{shipment.Id}", SalesService.View(shipment)) : Results.Ok(SalesService.View(shipment));
        }).RequireAuthorization(p => p.RequireRole(ShipmentWriters.Split(',')));

        api.MapGet("/shipments", async (string? status, long? tripId, DateOnly? from, DateOnly? to, HttpContext ctx, CashDb db, int page = 1, int pageSize = 50) =>
        {
            var warehouses = VisibleWarehouses(db, await Branches(ctx, db)).Select(w => w.Id);
            var query = db.Shipments.AsNoTracking().Include(s => s.Lines).Where(s => warehouses.Contains(s.WarehouseId) && (status == null || s.Status == status)
                && (tripId == null || s.TripId == tripId) && (from == null || s.Date >= from) && (to == null || s.Date <= to));
            (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
            var total = await query.CountAsync(ctx.RequestAborted);
            var rows = await query.OrderByDescending(s => s.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { page, pageSize, total, items = rows.Select(SalesService.View) });
        }).RequireAuthorization(p => p.RequireRole(SalesReaders.Split(',')));

        api.MapGet("/shipments/{id:long}", async (long id, HttpContext ctx, CashDb db) =>
        {
            var warehouses = VisibleWarehouses(db, await Branches(ctx, db)).Select(w => w.Id);
            var shipment = await db.Shipments.AsNoTracking().Include(s => s.Lines).SingleOrDefaultAsync(s => s.Id == id && warehouses.Contains(s.WarehouseId), ctx.RequestAborted);
            if (shipment is null) return Results.NotFound();
            var returns = await db.CustomerReturns.AsNoTracking().Include(r => r.Lines).Where(r => r.ShipmentId == id).OrderBy(r => r.Id).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { shipment = SalesService.View(shipment), returns = returns.Select(SalesService.View) });
        }).RequireAuthorization(p => p.RequireRole(SalesReaders.Split(',')));

        api.MapPost("/shipments/{id:long}/deliver", async (long id, DeliveryConfirmationInput input, HttpContext ctx, CashDb db, SalesService sales) =>
            Results.Ok(SalesService.View(await sales.Deliver(id, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole(DeliveryWriters.Split(',')));

        api.MapPost("/shipments/{id:long}/returns", async (long id, CustomerReturnInput input, HttpContext ctx, CashDb db, SalesService sales) =>
        {
            var (document, created) = await sales.Return(id, input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/shipments/{id}", SalesService.View(document)) : Results.Ok(SalesService.View(document));
        }).RequireAuthorization(p => p.RequireRole(ShipmentWriters.Split(',')));
    }
}
