using System.Data;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Внутренние складские документы: оприходование, перемещение, списание, инвентаризация, смена состояния.
/// Черновик можно отменить; проведённый документ не меняется (триггер в БД), исправление — сторнирующим документом.
/// </summary>
public sealed class StockDocumentService(CashDb db, IStockService stock, Audit audit)
{
    public const string JournalType = "stock_document";
    static readonly string[] Kinds = ["receipt", "transfer", "writeoff", "count", "state_change"];
    static readonly Dictionary<string, string> Prefix = new()
    {
        ["receipt"] = "ОПР", ["transfer"] = "ПРМ", ["writeoff"] = "СПС", ["count"] = "ИНВ", ["state_change"] = "СОС",
    };

    public static object View(StockDocument d) => new
    {
        d.Id, d.Number, d.Kind, d.WarehouseId, d.TargetWarehouseId, d.Date, d.Status, d.Reason, d.CorrectsDocumentId, d.CreatedAt, d.PostedAt, d.ReceivedAt,
        lines = d.Lines.OrderBy(l => l.Id).Select(l => new { l.Id, l.ProductId, l.LotId, l.LocationId, l.TargetLocationId, l.State, l.TargetState, l.Unit, l.UnitQuantity, l.Quantity, l.ExpectedQuantity, l.CountedQuantity }),
    };

    static string Text(string? value, int max, string error, bool required = true)
    {
        var text = value?.Trim() ?? "";
        if ((required && text.Length == 0) || text.Length > max || text.Contains('\0')) throw new BusinessException(error, 400);
        return text;
    }

    static void RequireBranch(long[]? branches, long branchId)
    {
        if (branches is not null && !branches.Contains(branchId)) throw new BusinessException("Нет доступа к складу филиала.", 403);
    }

    async Task<Warehouse> ActiveWarehouse(long id, long[]? branches, CancellationToken ct)
    {
        var warehouse = await db.Set<Warehouse>().AsNoTracking().SingleOrDefaultAsync(w => w.Id == id && w.Active, ct)
            ?? throw new BusinessException("Склад не найден.", 400);
        RequireBranch(branches, warehouse.BranchId);
        return warehouse;
    }

    /// <summary>Пересчёт упаковок в базовые единицы. Пустая единица или базовая — коэффициент 1.</summary>
    public static async Task<(string Unit, decimal Quantity)> ToBase(CashDb db, Product product, string? unit, decimal unitQuantity, CancellationToken ct)
    {
        var code = string.IsNullOrWhiteSpace(unit) ? product.BaseUnit : unit.Trim();
        if (code == product.BaseUnit) return (code, Quantity.ToBase(unitQuantity, 1m));
        var factor = await db.Set<ProductPackage>().AsNoTracking().Where(p => p.ProductId == product.Id && p.Unit == code).Select(p => (decimal?)p.Factor).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Единица измерения не найдена у товара.", 400);
        return (code, Quantity.ToBase(unitQuantity, factor));
    }

    public async Task<(StockDocument Document, bool Created)> Create(StockDocumentInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct,
        (string Type, long Id)? source = null, long? supplierId = null)
    {
        var kind = x.Kind?.Trim().ToLowerInvariant() ?? "";
        if (!Kinds.Contains(kind) || x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > today || x.Date < today.AddYears(-1) || x.Lines is not { Count: > 0 and <= 500 })
            throw new BusinessException("Проверьте вид, дату и строки складского документа.", 400);
        var reason = Text(x.Reason, 500, "Укажите причину (до 500 символов).", kind is "writeoff" or "state_change");
        if (await db.Set<StockDocument>().AsNoTracking().Include(d => d.Lines).SingleOrDefaultAsync(d => d.CreatedBy == actor && d.RequestKey == x.RequestKey, ct) is { } saved)
            return saved.Kind == kind && saved.WarehouseId == x.WarehouseId && saved.TargetWarehouseId == (kind == "transfer" ? x.TargetWarehouseId : null) && saved.Date == x.Date && saved.Lines.Count == x.Lines.Count
                ? (saved, false)
                : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        var warehouse = await ActiveWarehouse(x.WarehouseId, branches, ct);
        long? target = null;
        if (kind == "transfer")
        {
            var targetWarehouse = await db.Set<Warehouse>().AsNoTracking().SingleOrDefaultAsync(w => w.Id == x.TargetWarehouseId && w.Active, ct)
                ?? throw new BusinessException("Склад назначения не найден.", 400);
            target = targetWarehouse.Id;
        }
        var lines = new List<StockDocumentLine>();
        foreach (var l in x.Lines)
        {
            var product = await db.Set<Product>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == l.ProductId, ct) ?? throw new BusinessException("Товар не найден.", 400);
            if (kind == "receipt" && !product.Active) throw new BusinessException("Товар неактивен.", 409);
            var state = l.State?.Trim() is { Length: > 0 } s ? s : "available";
            if (!StockService.States.Contains(state)) throw new BusinessException("Неизвестное состояние товара.", 400);
            var line = new StockDocumentLine { ProductId = product.Id, State = state, Unit = product.BaseUnit };
            if (kind == "count")
            {
                if (l.CountedQuantity is not { } counted || !Quantity.IsValidOrZero(counted)) throw new BusinessException("Укажите фактическое количество.", 400);
                line.CountedQuantity = counted;
            }
            else
            {
                (line.Unit, line.Quantity) = await ToBase(db, product, l.Unit, l.UnitQuantity, ct);
                line.UnitQuantity = l.UnitQuantity;
            }
            line.LotId = l.LotId is { } lotId
                ? await db.Set<StockLot>().AnyAsync(t => t.Id == lotId && t.ProductId == product.Id, ct) ? lotId : throw new BusinessException("Партия не принадлежит товару.", 400)
                : kind is "receipt" or "count" ? await stock.ResolveLot(product.Id, l.LotNumber, l.ProductionDate, l.ExpiryDate, kind == "receipt" ? supplierId : null, ct)
                : throw new BusinessException("Укажите партию.", 400);
            if (kind == "receipt")
            {
                line.TargetLocationId = l.TargetLocationId ?? throw new BusinessException("Укажите ячейку размещения.", 400);
                line.TargetState = state;
                line.State = state;
            }
            else
            {
                line.LocationId = l.LocationId ?? throw new BusinessException("Укажите ячейку.", 400);
                if (kind == "transfer") line.TargetLocationId = l.TargetLocationId ?? throw new BusinessException("Укажите ячейку назначения.", 400);
                if (kind == "state_change")
                {
                    line.TargetState = l.TargetState?.Trim();
                    if (line.TargetState is null || !StockService.States.Contains(line.TargetState) || line.TargetState == state) throw new BusinessException("Укажите новое состояние товара.", 400);
                }
            }
            lines.Add(line);
        }
        await CheckLocations(lines, warehouse.Id, target, ct);
        await using var tx = await JoinableTransaction.Begin(db, IsolationLevel.ReadCommitted, ct);
        var document = new StockDocument
        {
            Number = $"{Prefix[kind]}-{x.Date.Year}-{await Numbers.Next(db, "dist:" + kind, x.Date.Year, ct):D6}",
            Kind = kind, WarehouseId = warehouse.Id, TargetWarehouseId = target, Date = x.Date, Reason = reason.Length == 0 ? null : reason,
            RequestKey = x.RequestKey, CreatedBy = actor, Lines = lines, SourceType = source?.Type, SourceId = source?.Id,
        };
        db.Set<StockDocument>().Add(document);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "stock_document_created", "stock_document", document.Id, new { document.Number, document.Kind, document.WarehouseId, document.TargetWarehouseId, lines = lines.Count });
        await tx.Commit(ct);
        return (document, true);
    }

    async Task CheckLocations(List<StockDocumentLine> lines, long warehouseId, long? targetWarehouseId, CancellationToken ct)
    {
        var ids = lines.SelectMany(l => new[] { l.LocationId, l.TargetLocationId }).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToArray();
        var owners = await db.Set<StorageLocation>().AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.WarehouseId, ct);
        foreach (var l in lines)
        {
            if (l.LocationId is { } from && (!owners.TryGetValue(from, out var w1) || w1 != warehouseId)) throw new BusinessException("Ячейка не принадлежит складу.", 400);
            var expected = targetWarehouseId ?? warehouseId;
            if (l.TargetLocationId is { } to && (!owners.TryGetValue(to, out var w2) || w2 != expected)) throw new BusinessException("Ячейка назначения не принадлежит складу.", 400);
            if (l.LocationId is { } a && l.TargetLocationId == a) throw new BusinessException("Ячейки отправления и назначения совпадают.", 400);
        }
    }

    /// <summary>Блокирует документ: дальше в этой транзакции его состояние никто не изменит.</summary>
    async Task<StockDocument> Lock(long id, long[]? branches, CancellationToken ct)
    {
        var document = await db.Set<StockDocument>().FromSqlInterpolated($"""SELECT * FROM "DistStockDocuments" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Документ не найден.", 404);
        await db.Entry(document).Collection(d => d.Lines).LoadAsync(ct);
        var branch = await db.Set<Warehouse>().Where(w => w.Id == document.WarehouseId).Select(w => w.BranchId).SingleAsync(ct);
        if (branches is not null && !branches.Contains(branch)) throw new BusinessException("Документ не найден.", 404);
        return document;
    }

    StockSource Source(StockDocument d, Guid actor) => new(JournalType, d.Id, d.Number, d.Reason, actor);

    public async Task<StockDocument> Post(long id, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await JoinableTransaction.Begin(db, IsolationLevel.ReadCommitted, ct);
        var d = await Lock(id, branches, ct);
        if (d.Status != "draft") throw new BusinessException("Провести можно только черновик.", 409);
        var w = d.WarehouseId;
        var entries = new List<StockEntry>();
        foreach (var l in d.Lines)
        {
            var lot = l.LotId!.Value;
            switch (d.Kind)
            {
                case "receipt":
                    entries.Add(new(new(w, l.TargetLocationId!.Value, l.ProductId, lot, l.State), l.Quantity));
                    break;
                case "writeoff":
                    entries.Add(new(new(w, l.LocationId!.Value, l.ProductId, lot, l.State), -l.Quantity));
                    break;
                case "state_change":
                    entries.Add(new(new(w, l.LocationId!.Value, l.ProductId, lot, l.State), -l.Quantity));
                    entries.Add(new(new(w, l.LocationId!.Value, l.ProductId, lot, l.TargetState!), l.Quantity));
                    break;
                case "transfer":
                    entries.Add(new(new(w, l.LocationId!.Value, l.ProductId, lot, l.State), -l.Quantity));
                    if (d.TargetWarehouseId == w) entries.Add(new(new(w, l.TargetLocationId!.Value, l.ProductId, lot, l.State), l.Quantity));
                    break;
                case "count":
                    // Учётное количество фиксируется под блокировкой остатка, расхождение проводится корректировкой.
                    var key = new StockKey(w, l.LocationId!.Value, l.ProductId, lot, l.State);
                    var (onHand, _) = await stock.LockQuantity(key, ct);
                    l.ExpectedQuantity = onHand;
                    l.Quantity = Math.Abs(l.CountedQuantity!.Value - onHand);
                    if (l.CountedQuantity != onHand) entries.Add(new(key, l.CountedQuantity.Value - onHand));
                    break;
            }
        }
        await db.SaveChangesAsync(ct);
        await stock.Apply(entries, Source(d, actor), ct);
        d.Status = d.Kind == "transfer" && d.TargetWarehouseId != w ? "in_transit" : "posted";
        (d.PostedAt, d.PostedBy) = (DateTime.UtcNow, actor);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "stock_document_posted", "stock_document", d.Id, new { d.Number, d.Kind, d.Status, movements = entries.Count });
        await tx.Commit(ct);
        return d;
    }

    /// <summary>Приёмка перемещения на складе назначения. Нужен доступ к филиалу склада назначения.</summary>
    public async Task<StockDocument> Receive(long id, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await JoinableTransaction.Begin(db, IsolationLevel.ReadCommitted, ct);
        var d = await Lock(id, null, ct);
        var targetBranch = await db.Set<Warehouse>().Where(x => x.Id == d.TargetWarehouseId).Select(x => (long?)x.BranchId).SingleOrDefaultAsync(ct);
        if (targetBranch is null || branches is not null && !branches.Contains(targetBranch.Value)) throw new BusinessException("Документ не найден.", 404);
        if (d.Status != "in_transit") throw new BusinessException("Принять можно только перемещение в пути.", 409);
        var entries = d.Lines.Select(l => new StockEntry(new(d.TargetWarehouseId!.Value, l.TargetLocationId!.Value, l.ProductId, l.LotId!.Value, l.State), l.Quantity)).ToList();
        await stock.Apply(entries, Source(d, actor), ct);
        (d.Status, d.ReceivedAt, d.ReceivedBy) = ("received", DateTime.UtcNow, actor);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "stock_transfer_received", "stock_document", d.Id, new { d.Number, d.TargetWarehouseId });
        await tx.Commit(ct);
        return d;
    }

    /// <summary>
    /// Сторно: обратные движения по журналу исходного документа. Если товар уже израсходован (продан, перемещён),
    /// сторно отклоняется — остаток никогда не уходит в минус.
    /// </summary>
    public async Task<StockDocument> Reverse(long id, string reason, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await JoinableTransaction.Begin(db, IsolationLevel.ReadCommitted, ct);
        var original = await Lock(id, branches, ct);
        if (original.Status is not ("posted" or "in_transit" or "received")) throw new BusinessException("Сторнировать можно только проведённый документ.", 409);
        var movements = await db.Set<StockMovement>().AsNoTracking().Where(m => m.DocumentType == JournalType && m.DocumentId == id).ToListAsync(ct);
        var today = BusinessClock.Today;
        var reversal = new StockDocument
        {
            Number = $"{Prefix[original.Kind]}-{today.Year}-{await Numbers.Next(db, "dist:" + original.Kind, today.Year, ct):D6}",
            Kind = original.Kind, WarehouseId = original.WarehouseId, TargetWarehouseId = original.TargetWarehouseId, Date = today, Reason = reason,
            CorrectsDocumentId = original.Id, CreatedBy = actor,
            Lines = original.Lines.Select(l => new StockDocumentLine
            {
                ProductId = l.ProductId, LotId = l.LotId, LocationId = l.LocationId, TargetLocationId = l.TargetLocationId, State = l.State, TargetState = l.TargetState,
                Unit = l.Unit, UnitQuantity = l.UnitQuantity, Quantity = l.Quantity, ExpectedQuantity = l.ExpectedQuantity, CountedQuantity = l.CountedQuantity,
            }).ToList(),
        };
        db.Set<StockDocument>().Add(reversal);
        await db.SaveChangesAsync(ct);
        await stock.Apply(movements.Select(m => new StockEntry(new(m.WarehouseId, m.LocationId, m.ProductId, m.LotId, m.State), -m.Quantity)).ToList(), Source(reversal, actor) with { Reason = reason }, ct);
        (reversal.Status, reversal.PostedAt, reversal.PostedBy) = ("posted", DateTime.UtcNow, actor);
        original.Status = "reversed";
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "stock_document_reversed", "stock_document", original.Id, new { original.Number, reversal = reversal.Number, reason });
        await tx.Commit(ct);
        return reversal;
    }

    public async Task Cancel(long id, string reason, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await JoinableTransaction.Begin(db, IsolationLevel.ReadCommitted, ct);
        var d = await Lock(id, branches, ct);
        if (d.Status != "draft") throw new BusinessException("Отменить можно только черновик. Проведённый документ сторнируется.", 409);
        (d.Status, d.Reason) = ("cancelled", reason);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "stock_document_cancelled", "stock_document", d.Id, new { d.Number, reason });
        await tx.Commit(ct);
    }
}
