using FaizaCash.Application;
using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using FaizaCash.Infrastructure.Services.Distribution;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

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
        }).RequireAuthorization(p => p.RequireRole(Readers.Split(',')));

        api.MapPost("/purchase-orders", async (PurchaseOrderInput input, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            var branches = await Branches(ctx, db);
            if (!await VisibleWarehouses(db, branches).AnyAsync(w => w.Id == input.WarehouseId && w.Active, ct)) return Results.NotFound();
            if (!await db.Set<PartnerProfile>().AnyAsync(p => p.CounterpartyId == input.SupplierId && p.IsSupplier && p.Status == "active", ct))
                throw new BusinessException("Поставщик не найден или не активен.", 400);
            if (input.Lines is null || input.Lines.Count == 0 || input.Lines.Any(x => x.Quantity <= 0 || x.UnitPrice < 0) || input.Lines.Select(x => x.ProductId).Distinct().Count() != input.Lines.Count)
                throw new BusinessException("Заказ должен содержать уникальные товары с положительным количеством.", 400);
            var existing = await db.PurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.CreatedBy == ctx.UserId() && x.RequestKey == input.RequestKey, ct);
            if (existing is not null) return Results.Ok(existing);
            var products = await db.Set<Product>().Where(x => input.Lines.Select(l => l.ProductId).Contains(x.Id) && x.Active).ToDictionaryAsync(x => x.Id, ct);
            if (products.Count != input.Lines.Count) throw new BusinessException("Один или несколько товаров не найдены.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var order = new PurchaseOrder { Number = $"PO-{DateTime.UtcNow:yyyyMMddHHmmssfff}", SupplierId = input.SupplierId, WarehouseId = input.WarehouseId, OrderDate = input.OrderDate, ExpectedDate = input.ExpectedDate, Note = Optional(input.Note, 500), CreatedBy = ctx.UserId(), RequestKey = input.RequestKey };
            order.Lines = input.Lines.Select(x => new PurchaseOrderLine { ProductId = x.ProductId, OrderedQuantity = x.Quantity, UnitPrice = x.UnitPrice }).ToList();
            db.PurchaseOrders.Add(order); await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "purchase_order_created", "purchase_order", order.Id, new { order.Number, order.SupplierId, order.WarehouseId, lines = order.Lines.Count });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/purchase-orders/{order.Id}", new { order.Id, order.Number, order.Status });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/order", async (long id, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var order = await db.PurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ctx.RequestAborted);
            if (order is null) return Results.NotFound();
            if (order.Status != "draft") throw new BusinessException("Заказать можно только черновик.", 409);
            if (!await VisibleWarehouses(db, await Branches(ctx, db)).AnyAsync(x => x.Id == order.WarehouseId, ctx.RequestAborted)) return Results.NotFound();
            order.Status = "ordered"; await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "purchase_order_ordered", "purchase_order", id, new { order.Number });
            return Results.Ok(new { order.Id, order.Number, order.Status });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/cancel", async (long id, CancelInput input, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var order = await db.PurchaseOrders.SingleOrDefaultAsync(x => x.Id == id, ctx.RequestAborted);
            if (order is null) return Results.NotFound();
            if (!await VisibleWarehouses(db, await Branches(ctx, db)).AnyAsync(x => x.Id == order.WarehouseId, ctx.RequestAborted)) return Results.NotFound();
            if (order.Status is "received" or "cancelled") throw new BusinessException("Заказ уже завершён.", 409);
            order.Status = "cancelled"; order.Note = $"{order.Note}\nОтмена: {Reason(input)}";
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "purchase_order_cancelled", "purchase_order", id, new { order.Number });
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));

        api.MapPost("/purchase-orders/{id:long}/receive", async (long id, PurchaseReceiptInput input, HttpContext ctx, CashDb db, StockDocumentService stock, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            var order = await db.PurchaseOrders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
            if (order is null) return Results.NotFound();
            if (order.Status is not ("ordered" or "partial")) throw new BusinessException("Принимать можно только заказанный заказ.", 409);
            if (!await VisibleWarehouses(db, await Branches(ctx, db)).AnyAsync(x => x.Id == order.WarehouseId, ct)) return Results.NotFound();
            if (input.Lines is null || input.Lines.Count == 0 || input.Lines.Any(x => x.Quantity <= 0)) throw new BusinessException("Укажите положительные количества приёмки.", 400);
            var byProduct = input.Lines.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
            foreach (var received in byProduct)
            {
                var line = order.Lines.SingleOrDefault(x => x.ProductId == received.Key) ?? throw new BusinessException("Товар отсутствует в заказе.", 400);
                if (line.ReceivedQuantity + received.Value > line.OrderedQuantity) throw new BusinessException("Приёмка превышает заказанное количество.", 409);
            }
            var stockInput = new StockDocumentInput("receipt", order.WarehouseId, null, input.Date, input.Reason, input.Lines.Select(x => new StockDocumentLineInput(x.ProductId, null, x.Quantity, null, x.LotNumber, x.ProductionDate, x.ExpiryDate, x.LocationId, null, "available", null, null)).ToList(), input.RequestKey);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var (document, _) = await stock.Create(stockInput, ctx.UserId(), await Branches(ctx, db), Local.Today, ct);
            await stock.Post(document.Id, ctx.UserId(), await Branches(ctx, db), ct);
            foreach (var line in order.Lines.Where(x => byProduct.ContainsKey(x.ProductId))) line.ReceivedQuantity += byProduct[line.ProductId];
            order.Status = order.Lines.All(x => x.ReceivedQuantity == x.OrderedQuantity) ? "received" : "partial";
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "purchase_order_received", "purchase_order", id, new { order.Number, stockDocumentId = document.Id, order.Status });
            await tx.CommitAsync(ct);
            return Results.Ok(new { order.Id, order.Number, order.Status, stockDocumentId = document.Id });
        }).RequireAuthorization(p => p.RequireRole(Writers.Split(',')));
    }
}
