using System.Data;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Закупки: заказ поставщику → приёмка. Приёмка в одной транзакции блокирует заказ (FOR UPDATE), проводит складской
/// документ оприходования и создаёт кредиторскую задолженность перед поставщиком через <see cref="ISettlementService"/>.
/// Повтор того же запроса (RequestKey) возвращает уже проведённую приёмку и не принимает товар второй раз.
/// </summary>
public sealed class ProcurementService(CashDb db, StockDocumentService stock, ISettlementService settlements, Audit audit)
{
    public const string SourceType = "purchase_order", Module = "purchases";

    public sealed record ReceiptResult(PurchaseOrder Order, long StockDocumentId, long? SettlementId, bool Replayed);

    public static object View(PurchaseOrder x) => new
    {
        x.Id, x.Number, x.SupplierId, x.WarehouseId, x.OrderDate, x.ExpectedDate, x.Status, x.Note,
        lines = x.Lines.OrderBy(l => l.Id).Select(l => new { l.Id, l.ProductId, l.OrderedQuantity, l.ReceivedQuantity, l.UnitPrice }),
        total = x.Lines.Sum(l => Quantity.LineAmount(l.OrderedQuantity, l.UnitPrice, 0))
    };

    public async Task<(PurchaseOrder Order, bool Created)> Create(PurchaseOrderInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty || x.OrderDate == DateOnly.MinValue || x.ExpectedDate < x.OrderDate) throw new BusinessException("Проверьте даты и ключ запроса.", 400);
        if (x.Lines is not { Count: > 0 and <= 500 } || x.Lines.Any(l => !Quantity.IsValid(l.Quantity) || !Money.IsValidBalance(l.UnitPrice))
            || x.Lines.Select(l => l.ProductId).Distinct().Count() != x.Lines.Count)
            throw new BusinessException("Заказ должен содержать уникальные товары с положительным количеством и ценой до копеек.", 400);
        var note = DistributionText.Optional(x.Note, 500);
        var saved = await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.CreatedBy == actor && o.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.SupplierId == x.SupplierId && saved.WarehouseId == x.WarehouseId && saved.OrderDate == x.OrderDate && saved.Lines.Count == x.Lines.Count
                && x.Lines.All(l => saved.Lines.Any(s => s.ProductId == l.ProductId && s.OrderedQuantity == l.Quantity && s.UnitPrice == l.UnitPrice))
                ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        await RequireWarehouse(x.WarehouseId, branches, ct);
        if (!await db.Set<PartnerProfile>().AnyAsync(p => p.CounterpartyId == x.SupplierId && p.IsSupplier && p.Status == "active" && p.Counterparty.Active, ct))
            throw new BusinessException("Поставщик не найден или не активен.", 400);
        var ids = x.Lines.Select(l => l.ProductId).ToArray();
        if (await db.Set<Product>().CountAsync(p => ids.Contains(p.Id) && p.Active, ct) != ids.Length) throw new BusinessException("Один или несколько товаров не найдены.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = new PurchaseOrder
        {
            Number = $"PO-{x.OrderDate.Year}-{await Numbers.Next(db, "dist:purchase_order", x.OrderDate.Year, ct):D6}", SupplierId = x.SupplierId, WarehouseId = x.WarehouseId,
            OrderDate = x.OrderDate, ExpectedDate = x.ExpectedDate, Note = note, CreatedBy = actor, RequestKey = x.RequestKey,
            Lines = x.Lines.Select(l => new PurchaseOrderLine { ProductId = l.ProductId, OrderedQuantity = l.Quantity, UnitPrice = l.UnitPrice }).ToList()
        };
        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "purchase_order_created", "purchase_order", order.Id, new { order.Number, order.SupplierId, order.WarehouseId, lines = order.Lines.Count });
        await tx.CommitAsync(ct);
        return (order, true);
    }

    public async Task<PurchaseOrder> MarkOrdered(long id, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await Lock(id, branches, ct);
        if (order.Status != "draft") throw new BusinessException("Заказать можно только черновик.", 409);
        order.Status = "ordered";
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "purchase_order_ordered", "purchase_order", id, new { order.Number });
        await tx.CommitAsync(ct);
        return order;
    }

    /// <summary>Отмена: черновик или заказанный без приёмок — полностью; частично принятый — закрывается на принятом количестве.</summary>
    public async Task<PurchaseOrder> Cancel(long id, string? reason, Guid actor, long[]? branches, CancellationToken ct)
    {
        var text = DistributionText.Required(reason, 500, "Укажите причину отмены (до 500 символов).");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await Lock(id, branches, ct);
        if (order.Status is "received" or "cancelled") throw new BusinessException("Заказ уже завершён.", 409);
        var partial = order.Status == "partial";
        order.Status = partial ? "received" : "cancelled";
        order.Note = DistributionText.Optional($"{order.Note}\nОтмена: {text}".Trim(), 500);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, partial ? "purchase_order_closed" : "purchase_order_cancelled", "purchase_order", id, new { order.Number, reason = text });
        await tx.CommitAsync(ct);
        return order;
    }

    public async Task<ReceiptResult> Receive(long id, PurchaseReceiptInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty) throw new BusinessException("Требуется ключ запроса.", 400);
        if (x.Lines is not { Count: > 0 and <= 500 } || x.Lines.Any(l => !Quantity.IsValid(l.Quantity) || l.LocationId is null))
            throw new BusinessException("Укажите положительные количества приёмки и ячейку размещения.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await Lock(id, branches, ct);
        var replay = await db.Set<StockDocument>().AsNoTracking().SingleOrDefaultAsync(d => d.CreatedBy == actor && d.RequestKey == x.RequestKey, ct);
        if (replay is not null)
        {
            if (replay.SourceType != SourceType || replay.SourceId != id) throw new BusinessException("Ключ уже использован для другого запроса.", 409);
            var settlementId = await db.Settlements.Where(s => s.SourceModule == Module && s.SourceDocumentType == "goods_receipt" && s.SourceDocumentId == replay.Id).Select(s => (long?)s.Id).SingleOrDefaultAsync(ct);
            return new ReceiptResult(order, replay.Id, settlementId, true);
        }
        if (order.Status is not ("ordered" or "partial")) throw new BusinessException("Принимать можно только заказанный заказ.", 409);
        var byProduct = x.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        foreach (var (productId, quantity) in byProduct)
        {
            var line = order.Lines.SingleOrDefault(l => l.ProductId == productId) ?? throw new BusinessException("Товар отсутствует в заказе.", 400);
            if (line.ReceivedQuantity + quantity > line.OrderedQuantity) throw new BusinessException("Приёмка превышает заказанное количество.", 409);
        }
        var input = new StockDocumentInput("receipt", order.WarehouseId, null, x.Date, x.Reason ?? $"Приёмка по заказу {order.Number}",
            x.Lines.Select(l => new StockDocumentLineInput(l.ProductId, null, l.Quantity, null, l.LotNumber, l.ProductionDate, l.ExpiryDate, null, l.LocationId, "available", null, null)).ToList(), x.RequestKey);
        var (document, _) = await stock.Create(input, actor, branches, today, ct, (SourceType, id), order.SupplierId);
        await stock.Post(document.Id, actor, branches, ct);
        foreach (var line in order.Lines.Where(l => byProduct.ContainsKey(l.ProductId))) line.ReceivedQuantity += byProduct[line.ProductId];
        order.Status = order.Lines.All(l => l.ReceivedQuantity == l.OrderedQuantity) ? "received" : "partial";
        await db.SaveChangesAsync(ct);
        var amount = order.Lines.Where(l => byProduct.ContainsKey(l.ProductId)).Sum(l => Quantity.LineAmount(byProduct[l.ProductId], l.UnitPrice, 0));
        long? settlement = null;
        if (amount > 0)
        {
            var terms = await db.Set<PartnerProfile>().Where(p => p.CounterpartyId == order.SupplierId).Select(p => p.PaymentTermsDays).SingleAsync(ct);
            var branch = await db.Set<Warehouse>().Where(w => w.Id == order.WarehouseId).Select(w => w.BranchId).SingleAsync(ct);
            settlement = await settlements.CreatePayable(new SettlementSource(Module, "goods_receipt", document.Id, $"{document.Number} / {order.Number}",
                order.SupplierId, branch, amount, x.Date.AddDays(terms), actor), ct);
        }
        await audit.Add(actor, "purchase_order_received", "purchase_order", id, new { order.Number, stockDocumentId = document.Id, order.Status, amount, settlement });
        await tx.CommitAsync(ct);
        return new ReceiptResult(order, document.Id, settlement, false);
    }

    async Task RequireWarehouse(long warehouseId, long[]? branches, CancellationToken ct)
    {
        var branch = await db.Set<Warehouse>().Where(w => w.Id == warehouseId && w.Active).Select(w => (long?)w.BranchId).SingleOrDefaultAsync(ct);
        if (branch is null || branches is not null && !branches.Contains(branch.Value)) throw new BusinessException("Склад не найден.", 404);
    }

    /// <summary>Блокирует заказ до конца транзакции; чужой филиал получает 404, как и несуществующий заказ.</summary>
    async Task<PurchaseOrder> Lock(long id, long[]? branches, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.FromSqlInterpolated($"""SELECT * FROM "DistPurchaseOrders" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Заказ не найден.", 404);
        var branch = await db.Set<Warehouse>().Where(w => w.Id == order.WarehouseId).Select(w => w.BranchId).SingleAsync(ct);
        if (branches is not null && !branches.Contains(branch)) throw new BusinessException("Заказ не найден.", 404);
        await db.Entry(order).Collection(o => o.Lines).LoadAsync(ct);
        return order;
    }
}

/// <summary>Проверка текстовых полей документов дистрибуции.</summary>
public static class DistributionText
{
    public static string Required(string? value, int max, string error)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > max || text.Contains('\0')) throw new BusinessException(error, 400);
        return text;
    }

    public static string? Optional(string? value, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Contains('\0')) throw new BusinessException("Некорректное значение.", 400);
        return text.Length > max ? text[..max] : text;
    }
}
