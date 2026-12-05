using System.Data;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Продажи V10: заказ клиента → подтверждение (кредитный лимит) → резерв FEFO → отгрузка (частичная) → доставка → возврат.
/// Деньги и товар двигают только отгрузка (склад −, дебиторка +) и возврат (склад +, обязательство перед клиентом),
/// оба — через единые сервисы <see cref="IStockService"/> и <see cref="ISettlementService"/> в одной транзакции.
/// Порядок блокировок: заказ → строки остатков (ячейка, партия, состояние) → задолженность.
/// </summary>
public sealed class SalesService(CashDb db, IStockService stock, ISettlementService settlements, Audit audit)
{
    public const string Module = "sales";

    sealed class BalanceRow
    {
        public long Id { get; set; }
        public long ProductId { get; set; }
        public long LotId { get; set; }
        public long LocationId { get; set; }
        public long WarehouseId { get; set; }
        public string State { get; set; } = "";
        public DateOnly? ExpiryDate { get; set; }
        public DateTime ReceivedAt { get; set; }
        public decimal OnHand { get; set; }
        public decimal Reserved { get; set; }
    }

    public static object View(SalesOrder o) => new
    {
        o.Id, o.Number, o.CustomerId, o.WarehouseId, o.PriceListId, o.RepresentativeId, o.OrderDate, o.DeliveryDate, o.Status, o.SalesMode, o.TotalAmount, o.Note, o.CancelReason, o.Version, o.CreatedAt, o.ConfirmedAt,
        lines = o.Lines.OrderBy(l => l.Id).Select(l => new { l.Id, l.ProductId, l.Quantity, l.UnitPrice, l.DiscountPercent, l.Amount, l.ReservedQuantity, l.ShippedQuantity, l.ReturnedQuantity })
    };

    public static object View(Shipment s) => new
    {
        s.Id, s.Number, s.SalesOrderId, s.WarehouseId, s.Date, s.Status, s.Amount, s.WeightKg, s.SettlementId, s.TripId, s.ReceivedByName, s.DeliveryNote, s.DeliveredAt, s.CreatedAt,
        lines = s.Lines.OrderBy(l => l.Id).Select(l => new { l.Id, l.SalesOrderLineId, l.ProductId, l.LotId, l.LocationId, l.Quantity, l.Amount, l.ReturnedQuantity })
    };

    public static object View(CustomerReturn r) => new
    {
        r.Id, r.Number, r.ShipmentId, r.Date, r.Reason, r.FromRoute, r.Amount, r.SettlementId, r.CreatedAt,
        lines = r.Lines.OrderBy(l => l.Id).Select(l => new { l.Id, l.ShipmentLineId, l.Quantity, l.Amount, l.LocationId, l.State })
    };

    // ---------- Заказ ----------

    public async Task<(SalesOrder Order, bool Created)> Create(SalesOrderInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty || x.OrderDate == DateOnly.MinValue || x.OrderDate > today || x.OrderDate < today.AddYears(-1) || x.DeliveryDate < x.OrderDate)
            throw new BusinessException("Проверьте даты заказа и ключ запроса.", 400);
        if (x.Lines is not { Count: > 0 and <= 500 } || x.Lines.Select(l => l.ProductId).Distinct().Count() != x.Lines.Count
            || x.Lines.Any(l => !Quantity.IsValid(l.Quantity) || l.DiscountPercent is < 0 or > 100 || decimal.Round(l.DiscountPercent, 2) != l.DiscountPercent || l.UnitPrice is { } p && !Money.IsValidBalance(p)))
            throw new BusinessException("Заказ должен содержать уникальные товары, положительное количество, цену до копеек и скидку от 0 до 100 %.", 400);
        var note = DistributionText.Optional(x.Note, 500);
        var mode = string.IsNullOrWhiteSpace(x.SalesMode) ? "pre_selling" : x.SalesMode.Trim();
        if (mode is not ("pre_selling" or "van_selling")) throw new BusinessException("Неизвестный режим продажи.", 400);
        // Van Selling: товар продаётся с машины в день визита, поэтому дата доставки равна дате заказа.
        var deliveryDate = mode == "van_selling" ? x.OrderDate : x.DeliveryDate;
        if (mode == "van_selling" && x.DeliveryDate is { } asked && asked != x.OrderDate) throw new BusinessException("При продаже с машины дата доставки совпадает с датой заказа.", 400);
        var saved = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.CreatedBy == actor && o.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.CustomerId == x.CustomerId && saved.WarehouseId == x.WarehouseId && saved.OrderDate == x.OrderDate && saved.SalesMode == mode && saved.Lines.Count == x.Lines.Count
                && x.Lines.All(l => saved.Lines.Any(s => s.ProductId == l.ProductId && s.Quantity == l.Quantity && s.DiscountPercent == l.DiscountPercent && (l.UnitPrice is null || l.UnitPrice == s.UnitPrice)))
                ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        await RequireWarehouse(x.WarehouseId, branches, ct);
        var kind = await db.Set<Warehouse>().Where(w => w.Id == x.WarehouseId).Select(w => w.Kind).SingleAsync(ct);
        if (mode == "van_selling" && kind != "vehicle") throw new BusinessException("Продажа с машины оформляется только со склада машины.", 400);
        if (mode == "pre_selling" && kind == "vehicle") throw new BusinessException("Заказ с доставкой оформляется со склада филиала, а не машины.", 400);
        if (!await db.Set<PartnerProfile>().AnyAsync(p => p.CounterpartyId == x.CustomerId && p.IsCustomer && p.Status == "active" && p.Counterparty.Active, ct))
            throw new BusinessException("Клиент не найден или не активен.", 400);
        if (x.RepresentativeId is { } rep && !await db.Users.AnyAsync(u => u.Id == rep && u.Active, ct)) throw new BusinessException("Торговый представитель не найден.", 400);
        if (x.PriceListId is { } list && !await db.Set<PriceList>().AnyAsync(p => p.Id == list && p.Active && p.Kind == "sale", ct)) throw new BusinessException("Прайс-лист продаж не найден.", 400);
        var ids = x.Lines.Select(l => l.ProductId).ToArray();
        if (await db.Set<Product>().CountAsync(p => ids.Contains(p.Id) && p.Active, ct) != ids.Length) throw new BusinessException("Один или несколько товаров не найдены.", 400);
        var prices = x.PriceListId is null ? [] : await db.Set<ProductPrice>().AsNoTracking()
            .Where(p => p.PriceListId == x.PriceListId && ids.Contains(p.ProductId) && p.ValidFrom <= x.OrderDate)
            .GroupBy(p => p.ProductId).Select(g => g.OrderByDescending(p => p.ValidFrom).ThenByDescending(p => p.Id).First()).ToDictionaryAsync(p => p.ProductId, p => p.Price, ct);
        var lines = x.Lines.Select(l =>
        {
            var price = l.UnitPrice ?? (prices.TryGetValue(l.ProductId, out var listed) ? listed : throw new BusinessException("Для товара нет цены в прайс-листе на дату заказа. Укажите цену.", 400));
            return new SalesOrderLine { ProductId = l.ProductId, Quantity = l.Quantity, UnitPrice = price, DiscountPercent = l.DiscountPercent, Amount = Quantity.LineAmount(l.Quantity, price, l.DiscountPercent) };
        }).ToList();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = new SalesOrder
        {
            Number = $"SO-{x.OrderDate.Year}-{await Numbers.Next(db, "dist:sales_order", x.OrderDate.Year, ct):D6}", CustomerId = x.CustomerId, WarehouseId = x.WarehouseId,
            PriceListId = x.PriceListId, RepresentativeId = x.RepresentativeId, OrderDate = x.OrderDate, DeliveryDate = deliveryDate, SalesMode = mode, Note = note,
            TotalAmount = lines.Sum(l => l.Amount), RequestKey = x.RequestKey, CreatedBy = actor, Lines = lines
        };
        db.SalesOrders.Add(order);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "sales_order_created", "sales_order", order.Id, new { order.Number, order.CustomerId, order.TotalAmount, order.SalesMode, lines = lines.Count });
        await tx.CommitAsync(ct);
        return (order, true);
    }

    /// <summary>
    /// Подтверждение: открытая дебиторка клиента + неотгруженная часть других подтверждённых заказов + этот заказ
    /// не превышают кредитный лимит клиента (если он задан). Проверка под блокировкой профиля клиента.
    /// </summary>
    public async Task<SalesOrder> Confirm(long id, int version, Guid actor, long[]? branches, CancellationToken ct) => await InTransaction(id, version, branches, async order =>
    {
        DocumentStates.Require("sales_order", order.Status, "confirmed");
        var limit = (await db.Set<PartnerProfile>().FromSqlInterpolated($"""SELECT * FROM "DistPartnerProfiles" WHERE "CounterpartyId" = {order.CustomerId} FOR UPDATE""").SingleAsync(ct)).CreditLimit;
        if (limit is { } credit)
        {
            var debt = await db.Settlements.Where(s => s.CounterpartyId == order.CustomerId && s.Direction == "receivable" && (s.Status == "open" || s.Status == "partially_paid")).SumAsync(s => (decimal?)(s.TotalAmount - s.PaidAmount), ct) ?? 0m;
            var pending = await db.SalesOrderLines.Where(l => l.SalesOrder.CustomerId == order.CustomerId && l.SalesOrderId != order.Id
                    && (l.SalesOrder.Status == "confirmed" || l.SalesOrder.Status == "reserved" || l.SalesOrder.Status == "partially_shipped"))
                .Select(l => new { l.Quantity, l.ShippedQuantity, l.UnitPrice, l.DiscountPercent }).ToListAsync(ct);
            var exposure = debt + pending.Sum(l => Quantity.LineAmount(l.Quantity - l.ShippedQuantity, l.UnitPrice, l.DiscountPercent)) + order.TotalAmount;
            if (exposure > credit) throw new BusinessException($"Превышен кредитный лимит клиента: лимит {credit:0.00}, с учётом заказа {exposure:0.00}.", 409);
        }
        (order.Status, order.ConfirmedAt, order.ConfirmedBy) = ("confirmed", DateTime.UtcNow, actor);
        return ("sales_order_confirmed", (object)new { order.Number, order.TotalAmount, limit });
    }, actor, ct);

    /// <summary>Резерв FEFO всего неотгруженного количества. Если товара не хватает хотя бы по одной строке, ничего не резервируется.</summary>
    public async Task<SalesOrder> Reserve(long id, int version, Guid actor, long[]? branches, DateOnly today, CancellationToken ct) => await InTransaction(id, version, branches, async order =>
    {
        DocumentStates.Require("sales_order", order.Status, "reserved");
        var need = order.Lines.Where(l => l.Quantity - l.ShippedQuantity - l.ReservedQuantity > 0).ToDictionary(l => l.ProductId);
        var products = need.Keys.ToArray();
        var shipDate = order.DeliveryDate is { } d && d > today ? d : today;
        var rows = await db.Database.SqlQuery<BalanceRow>($"""
            SELECT b."Id", b."ProductId", b."LotId", b."LocationId", b."WarehouseId", b."State", l."ExpiryDate", l."ReceivedAt", b."OnHand", b."Reserved"
            FROM "DistStockBalances" b JOIN "DistStockLots" l ON l."Id" = b."LotId"
            WHERE b."WarehouseId" = {order.WarehouseId} AND b."State" = 'available' AND b."ProductId" = ANY({products}) AND b."OnHand" > b."Reserved"
            ORDER BY b."LocationId", b."LotId", b."State" FOR UPDATE OF b
            """).ToListAsync(ct);
        var reserved = 0m;
        foreach (var line in need.Values.OrderBy(l => l.Id))
        {
            var quantity = line.Quantity - line.ShippedQuantity - line.ReservedQuantity;
            var candidates = rows.Where(r => r.ProductId == line.ProductId).Select(r => new StockCandidate(r.Id, r.LotId, r.ExpiryDate, r.ReceivedAt, r.OnHand - r.Reserved)).ToList();
            var picks = StockAllocator.Allocate(candidates, quantity, shipDate)
                ?? throw new BusinessException($"Недостаточно товара для резерва: доступно {candidates.Where(c => c.ExpiryDate is null || c.ExpiryDate >= shipDate).Sum(c => c.Available):0.###}, требуется {quantity:0.###}.", 409);
            foreach (var pick in picks)
            {
                var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "DistStockBalances" SET "Reserved" = "Reserved" + {pick.Quantity} WHERE "Id" = {pick.BalanceId} AND "OnHand" - "Reserved" >= {pick.Quantity}""", ct);
                if (changed != 1) throw new BusinessException("Остаток изменился во время резервирования. Повторите попытку.", 409);
                db.StockReservations.Add(new StockReservation { SalesOrderLineId = line.Id, StockBalanceId = pick.BalanceId, Quantity = pick.Quantity });
            }
            line.ReservedQuantity += quantity;
            reserved += quantity;
        }
        order.Status = "reserved";
        return ("sales_order_reserved", (object)new { order.Number, reserved });
    }, actor, ct);

    /// <summary>Снятие резерва: заказ возвращается в «подтверждён», товар снова доступен.</summary>
    public async Task<SalesOrder> Release(long id, int version, Guid actor, long[]? branches, CancellationToken ct) => await InTransaction(id, version, branches, async order =>
    {
        DocumentStates.Require("sales_order", order.Status, "confirmed");
        var released = await ReleaseReservations(order, ct);
        order.Status = "confirmed";
        return ("sales_order_released", (object)new { order.Number, released });
    }, actor, ct);

    public async Task<SalesOrder> Cancel(long id, int version, string? reason, Guid actor, long[]? branches, CancellationToken ct)
    {
        var text = DistributionText.Required(reason, 500, "Укажите причину отмены (до 500 символов).");
        return await InTransaction(id, version, branches, async order =>
        {
            DocumentStates.Require("sales_order", order.Status, "cancelled");
            var released = await ReleaseReservations(order, ct);
            (order.Status, order.CancelReason) = ("cancelled", text);
            return ("sales_order_cancelled", (object)new { order.Number, reason = text, released });
        }, actor, ct);
    }

    /// <summary>Закрытие частично отгруженного заказа: остаток не будет отгружен, его резерв снимается.</summary>
    public async Task<SalesOrder> Close(long id, int version, string? reason, Guid actor, long[]? branches, CancellationToken ct)
    {
        var text = DistributionText.Optional(reason, 500);
        return await InTransaction(id, version, branches, async order =>
        {
            DocumentStates.Require("sales_order", order.Status, "closed");
            var released = await ReleaseReservations(order, ct);
            (order.Status, order.CancelReason) = ("closed", text ?? order.CancelReason);
            return ("sales_order_closed", (object)new { order.Number, reason = text, released });
        }, actor, ct);
    }

    // ---------- Отгрузка ----------

    public async Task<(Shipment Shipment, bool Created)> Ship(long orderId, ShipmentInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > today) throw new BusinessException("Проверьте дату отгрузки и ключ запроса.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await LockOrder(orderId, branches, ct);
        var saved = await db.Shipments.AsNoTracking().Include(s => s.Lines).SingleOrDefaultAsync(s => s.CreatedBy == actor && s.RequestKey == x.RequestKey, ct);
        if (saved is not null) return saved.SalesOrderId == orderId ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        if (order.Status is not ("reserved" or "partially_shipped")) throw new BusinessException("Отгрузить можно только зарезервированный заказ.", 409);
        if (x.Date < order.OrderDate) throw new BusinessException("Дата отгрузки раньше даты заказа.", 400);
        Dictionary<long, decimal> quantities;
        if (x.Lines is null) quantities = order.Lines.Where(l => l.ReservedQuantity > 0).ToDictionary(l => l.Id, l => l.ReservedQuantity);
        else
        {
            if (x.Lines.Count == 0 || x.Lines.Select(l => l.SalesOrderLineId).Distinct().Count() != x.Lines.Count || x.Lines.Any(l => !Quantity.IsValid(l.Quantity)))
                throw new BusinessException("Укажите уникальные строки заказа и положительные количества.", 400);
            quantities = x.Lines.ToDictionary(l => l.SalesOrderLineId, l => l.Quantity);
            foreach (var (lineId, quantity) in quantities)
            {
                var line = order.Lines.SingleOrDefault(l => l.Id == lineId) ?? throw new BusinessException("Строка не принадлежит заказу.", 400);
                if (quantity > line.ReservedQuantity) throw new BusinessException("Отгрузка превышает зарезервированное количество.", 409);
            }
        }
        if (quantities.Count == 0) throw new BusinessException("Нет зарезервированного товара для отгрузки.", 409);
        var lineIds = quantities.Keys.ToArray();
        var reservations = await db.StockReservations.Where(r => lineIds.Contains(r.SalesOrderLineId) && r.Status == "active").ToListAsync(ct);
        var balances = await LockBalances(reservations.Select(r => r.StockBalanceId), ct);
        var products = await db.Set<Product>().AsNoTracking().Where(p => order.Lines.Select(l => l.ProductId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var shipment = new Shipment
        {
            Number = $"SH-{x.Date.Year}-{await Numbers.Next(db, "dist:shipment", x.Date.Year, ct):D6}", SalesOrderId = order.Id, WarehouseId = order.WarehouseId, Date = x.Date,
            RequestKey = x.RequestKey, CreatedBy = actor
        };
        var entries = new List<StockEntry>();
        foreach (var line in order.Lines.Where(l => quantities.ContainsKey(l.Id)).OrderBy(l => l.Id))
        {
            var quantity = quantities[line.Id];
            var left = quantity;
            var lineTotal = Quantity.LineAmount(quantity, line.UnitPrice, line.DiscountPercent);
            var picks = new List<ShipmentLine>();
            // FEFO: сначала резервы партий с ближайшим сроком годности.
            foreach (var r in reservations.Where(r => r.SalesOrderLineId == line.Id).OrderBy(r => balances[r.StockBalanceId].ExpiryDate is null).ThenBy(r => balances[r.StockBalanceId].ExpiryDate).ThenBy(r => r.Id))
            {
                if (left == 0) break;
                var take = Math.Min(left, r.Quantity - r.ConsumedQuantity);
                if (take <= 0) continue;
                r.ConsumedQuantity += take;
                if (r.ConsumedQuantity == r.Quantity) r.Status = "consumed";
                var b = balances[r.StockBalanceId];
                await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "DistStockBalances" SET "Reserved" = "Reserved" - {take} WHERE "Id" = {b.Id}""", ct);
                entries.Add(new StockEntry(new StockKey(b.WarehouseId, b.LocationId, b.ProductId, b.LotId, b.State), -take));
                picks.Add(new ShipmentLine { SalesOrderLineId = line.Id, ProductId = line.ProductId, LotId = b.LotId, LocationId = b.LocationId, Quantity = take,
                    Amount = Quantity.LineAmount(take, line.UnitPrice, line.DiscountPercent) });
                left -= take;
            }
            if (left != 0) throw new BusinessException("Резерв строки не совпадает с остатками. Снимите и повторите резерв.", 409);
            picks[^1].Amount = lineTotal - picks.Take(picks.Count - 1).Sum(p => p.Amount); // копейки округления — в последней партии
            shipment.Lines.AddRange(picks);
            (line.ReservedQuantity, line.ShippedQuantity) = (line.ReservedQuantity - quantity, line.ShippedQuantity + quantity);
            shipment.WeightKg += quantity * products[line.ProductId].WeightKg;
        }
        shipment.Amount = shipment.Lines.Sum(l => l.Amount);
        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);
        await stock.Apply(entries, new StockSource("shipment", shipment.Id, shipment.Number, $"Отгрузка по заказу {order.Number}", actor), ct);
        order.Status = DocumentStates.SalesStatusAfterShipment(order.Lines.Select(l => (l.Quantity, l.ShippedQuantity)));
        order.Version++;
        if (shipment.Amount > 0)
        {
            var terms = await db.Set<PartnerProfile>().Where(p => p.CounterpartyId == order.CustomerId).Select(p => p.PaymentTermsDays).SingleAsync(ct);
            shipment.SettlementId = await settlements.CreateReceivable(new SettlementSource(Module, "shipment", shipment.Id, $"{shipment.Number} / {order.Number}", order.CustomerId,
                await WarehouseBranch(order.WarehouseId, ct), shipment.Amount, x.Date.AddDays(terms), actor), ct);
        }
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "shipment_posted", "shipment", shipment.Id, new { shipment.Number, order = order.Number, shipment.Amount, order.Status, shipment.SettlementId });
        await tx.CommitAsync(ct);
        return (shipment, true);
    }

    /// <summary>Подтверждение получения клиентом. Отгрузка в рейсе подтверждается, только когда рейс в пути.</summary>
    public async Task<Shipment> Deliver(long shipmentId, DeliveryConfirmationInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var receivedBy = DistributionText.Required(x.ReceivedByName, 160, "Укажите, кто принял товар (до 160 символов).");
        var note = DistributionText.Optional(x.Note, 500);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var (order, shipment) = await LockShipment(shipmentId, branches, ct);
        if (shipment.Status != "posted") throw new BusinessException("Подтвердить можно только отгруженный и ещё не доставленный товар.", 409);
        if (shipment.TripId is { } trip && await db.DeliveryTrips.Where(t => t.Id == trip).Select(t => t.Status).SingleAsync(ct) != "in_progress")
            throw new BusinessException("Рейс этой отгрузки ещё не выехал или уже завершён.", 409);
        (shipment.Status, shipment.ReceivedByName, shipment.DeliveryNote, shipment.DeliveredAt, shipment.DeliveredBy) = ("delivered", receivedBy, note, DateTime.UtcNow, actor);
        await db.SaveChangesAsync(ct);
        if (order.Status == "shipped" && !await db.Shipments.AnyAsync(s => s.SalesOrderId == order.Id && s.Status == "posted", ct))
        {
            order.Status = "delivered";
            order.Version++;
            await db.SaveChangesAsync(ct);
        }
        await audit.Add(actor, "shipment_delivered", "shipment", shipment.Id, new { shipment.Number, receivedBy, orderStatus = order.Status });
        await tx.CommitAsync(ct);
        return shipment;
    }

    // ---------- Возврат ----------

    public async Task<(CustomerReturn Return, bool Created)> Return(long shipmentId, CustomerReturnInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > today) throw new BusinessException("Проверьте дату возврата и ключ запроса.", 400);
        var reason = DistributionText.Required(x.Reason, 500, "Укажите причину возврата (до 500 символов).");
        if (x.Lines is not { Count: > 0 and <= 500 } || x.Lines.Select(l => l.ShipmentLineId).Distinct().Count() != x.Lines.Count || x.Lines.Any(l => !Quantity.IsValid(l.Quantity)))
            throw new BusinessException("Укажите уникальные строки отгрузки и положительные количества.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var (order, shipment) = await LockShipment(shipmentId, branches, ct);
        var saved = await db.CustomerReturns.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.CreatedBy == actor && r.RequestKey == x.RequestKey, ct);
        if (saved is not null) return saved.ShipmentId == shipmentId ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        if (shipment.Status is not ("posted" or "delivered")) throw new BusinessException("По этой отгрузке возврат уже оформлен полностью.", 409);
        if (x.Date < shipment.Date) throw new BusinessException("Дата возврата раньше даты отгрузки.", 400);
        if (x.FromRoute && shipment.Status != "posted") throw new BusinessException("Возврат с маршрута возможен только до подтверждения доставки.", 409);
        await db.Entry(shipment).Collection(s => s.Lines).LoadAsync(ct);
        var shipmentLineIds = shipment.Lines.Select(l => l.Id).ToArray();
        var returnedAmounts = await db.Set<CustomerReturnLine>().Where(l => shipmentLineIds.Contains(l.ShipmentLineId)).GroupBy(l => l.ShipmentLineId)
            .Select(g => new { g.Key, Amount = g.Sum(l => l.Amount) }).ToDictionaryAsync(g => g.Key, g => g.Amount, ct);
        var document = new CustomerReturn
        {
            Number = $"RT-{x.Date.Year}-{await Numbers.Next(db, "dist:customer_return", x.Date.Year, ct):D6}", ShipmentId = shipment.Id, Date = x.Date, Reason = reason,
            FromRoute = x.FromRoute, RequestKey = x.RequestKey, CreatedBy = actor
        };
        var entries = new List<StockEntry>();
        foreach (var l in x.Lines)
        {
            var line = shipment.Lines.SingleOrDefault(s => s.Id == l.ShipmentLineId) ?? throw new BusinessException("Строка не принадлежит отгрузке.", 400);
            var remaining = line.Quantity - line.ReturnedQuantity;
            if (l.Quantity > remaining) throw new BusinessException("Возврат превышает отгруженное количество.", 409);
            var state = string.IsNullOrWhiteSpace(l.State) ? "available" : l.State.Trim();
            if (!StockService.States.Contains(state)) throw new BusinessException("Состояние возвращённого товара: available, quarantine или blocked.", 400);
            // Сумма пропорциональна количеству; при возврате остатка строки — точный остаток суммы, без потери копеек.
            var amount = l.Quantity == remaining ? line.Amount - returnedAmounts.GetValueOrDefault(line.Id) : decimal.Round(line.Amount * l.Quantity / line.Quantity, 2, MidpointRounding.AwayFromZero);
            document.Lines.Add(new CustomerReturnLine { ShipmentLineId = line.Id, Quantity = l.Quantity, Amount = amount, LocationId = l.LocationId, State = state });
            entries.Add(new StockEntry(new StockKey(shipment.WarehouseId, l.LocationId, line.ProductId, line.LotId, state), l.Quantity));
            line.ReturnedQuantity += l.Quantity;
            order.Lines.Single(o => o.Id == line.SalesOrderLineId).ReturnedQuantity += l.Quantity;
        }
        document.Amount = document.Lines.Sum(l => l.Amount);
        if (shipment.Lines.All(l => l.ReturnedQuantity == l.Quantity)) shipment.Status = "returned";
        db.CustomerReturns.Add(document);
        await db.SaveChangesAsync(ct);
        await stock.Apply(entries, new StockSource("customer_return", document.Id, document.Number, reason, actor), ct);
        order.Version++;
        if (document.Amount > 0)
            document.SettlementId = await settlements.CreatePayable(new SettlementSource(Module, "customer_return", document.Id, $"{document.Number} / {shipment.Number}", order.CustomerId,
                await WarehouseBranch(order.WarehouseId, ct), document.Amount, x.Date, actor), ct);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "customer_return_posted", "customer_return", document.Id, new { document.Number, shipment = shipment.Number, document.Amount, x.FromRoute, document.SettlementId });
        await tx.CommitAsync(ct);
        return (document, true);
    }

    // ---------- Общие шаги ----------

    async Task<SalesOrder> InTransaction(long id, int version, long[]? branches, Func<SalesOrder, Task<(string Action, object Data)>> work, Guid actor, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await LockOrder(id, branches, ct);
        if (order.Version != version) throw new BusinessException("Заказ изменён другим пользователем. Обновите его.", 409);
        var (action, data) = await work(order);
        order.Version++;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, action, "sales_order", order.Id, data);
        await tx.CommitAsync(ct);
        return order;
    }

    async Task<decimal> ReleaseReservations(SalesOrder order, CancellationToken ct)
    {
        var lineIds = order.Lines.Select(l => l.Id).ToArray();
        var reservations = await db.StockReservations.Where(r => lineIds.Contains(r.SalesOrderLineId) && r.Status == "active").ToListAsync(ct);
        await LockBalances(reservations.Select(r => r.StockBalanceId), ct);
        var released = 0m;
        foreach (var r in reservations)
        {
            var left = r.Quantity - r.ConsumedQuantity;
            await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "DistStockBalances" SET "Reserved" = "Reserved" - {left} WHERE "Id" = {r.StockBalanceId}""", ct);
            r.Status = "released";
            released += left;
        }
        foreach (var line in order.Lines) line.ReservedQuantity = 0;
        return released;
    }

    /// <summary>Блокирует строки остатков в том же порядке, что и <see cref="StockService"/>: ячейка, партия, состояние.</summary>
    async Task<Dictionary<long, BalanceRow>> LockBalances(IEnumerable<long> ids, CancellationToken ct)
    {
        var array = ids.Distinct().ToArray();
        if (array.Length == 0) return [];
        return (await db.Database.SqlQuery<BalanceRow>($"""
            SELECT b."Id", b."ProductId", b."LotId", b."LocationId", b."WarehouseId", b."State", l."ExpiryDate", l."ReceivedAt", b."OnHand", b."Reserved"
            FROM "DistStockBalances" b JOIN "DistStockLots" l ON l."Id" = b."LotId"
            WHERE b."Id" = ANY({array}) ORDER BY b."LocationId", b."LotId", b."State" FOR UPDATE OF b
            """).ToListAsync(ct)).ToDictionary(b => b.Id);
    }

    async Task<SalesOrder> LockOrder(long id, long[]? branches, CancellationToken ct)
    {
        var order = await db.SalesOrders.FromSqlInterpolated($"""SELECT * FROM "DistSalesOrders" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Заказ не найден.", 404);
        var branch = await WarehouseBranch(order.WarehouseId, ct);
        if (branches is not null && !branches.Contains(branch)) throw new BusinessException("Заказ не найден.", 404);
        await db.Entry(order).Collection(o => o.Lines).LoadAsync(ct);
        return order;
    }

    async Task<(SalesOrder Order, Shipment Shipment)> LockShipment(long id, long[]? branches, CancellationToken ct)
    {
        var orderId = await db.Shipments.Where(s => s.Id == id).Select(s => (long?)s.SalesOrderId).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Отгрузка не найдена.", 404);
        var order = await LockOrder(orderId, branches, ct);
        var shipment = await db.Shipments.FromSqlInterpolated($"""SELECT * FROM "DistShipments" WHERE "Id" = {id} FOR UPDATE""").SingleAsync(ct);
        return (order, shipment);
    }

    async Task RequireWarehouse(long warehouseId, long[]? branches, CancellationToken ct)
    {
        var branch = await db.Set<Warehouse>().Where(w => w.Id == warehouseId && w.Active).Select(w => (long?)w.BranchId).SingleOrDefaultAsync(ct);
        if (branch is null || branches is not null && !branches.Contains(branch.Value)) throw new BusinessException("Склад не найден.", 404);
    }

    Task<long> WarehouseBranch(long warehouseId, CancellationToken ct) => db.Set<Warehouse>().Where(w => w.Id == warehouseId).Select(w => w.BranchId).SingleAsync(ct);
}
