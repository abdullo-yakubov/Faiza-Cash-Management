using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

public static partial class DistributionApi
{
    internal const string EquipmentReaders = Readers + ",marketer,sales_rep";

    /// <summary>
    /// Торговое оборудование у клиентов (V10.1.1). Видимость — по филиалам сотрудника (BranchScope);
    /// перемещения — администратор, руководитель и маркетолог; каждое изменение записывается в журнал аудита.
    /// </summary>
    static void MapEquipment(RouteGroupBuilder api)
    {
        api.MapGet("/equipment", async (string? status, long? customerId, HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            var query = db.Set<TradeEquipment>().AsNoTracking().Where(e => branches == null || branches.Contains(e.BranchId));
            if (!string.IsNullOrEmpty(status)) query = query.Where(e => e.Status == status);
            if (customerId is { } c) query = query.Where(e => e.CustomerId == c);
            var rows = await query.OrderBy(e => e.Code).Take(1000).Select(e => new
            {
                e.Id, e.Code, e.Kind, e.Model, e.SerialNumber, e.BranchId, branch = db.Branches.Where(b => b.Id == e.BranchId).Select(b => b.Name).FirstOrDefault(),
                e.CustomerId, customer = db.Counterparties.Where(x => x.Id == e.CustomerId).Select(x => x.Name).FirstOrDefault(), e.Status, e.InstalledOn, e.Note, e.Version,
            }).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { total = rows.Count, installed = rows.Count(r => r.Status == "installed"), items = rows });
        }).RequireAuthorization(p => p.RequireRole(EquipmentReaders.Split(',')));

        api.MapPost("/equipment", async (TradeEquipmentInput x, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            var code = Code(x.Code);
            var kind = x.Kind?.Trim();
            if (kind is not ("fridge" or "showcase" or "rack" or "display" or "other")) throw new BusinessException("Неизвестный вид оборудования.", 400);
            var branches = await Branches(ctx, db);
            if (branches is not null && !branches.Contains(x.BranchId)) throw new BusinessException("Нет доступа к филиалу.", 403);
            if (!await db.Branches.AnyAsync(b => b.Id == x.BranchId && b.Active, ct)) throw new BusinessException("Филиал не найден.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, "dist-equipment:" + code, ct);
            if (await db.Set<TradeEquipment>().AnyAsync(e => e.Code == code, ct)) throw new BusinessException("Оборудование с таким инвентарным номером уже есть.", 409);
            var row = new TradeEquipment { Code = code, Kind = kind, Model = Name(x.Model, 120), SerialNumber = Optional(x.SerialNumber, 60), BranchId = x.BranchId, Note = Optional(x.Note, 500), CreatedBy = ctx.UserId() };
            db.Set<TradeEquipment>().Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_equipment_created", "trade_equipment", row.Id, new { row.Code, row.Kind, row.Model, row.BranchId }, new AuditScope(BranchId: row.BranchId));
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/equipment/{row.Id}", new { row.Id, row.Code, row.Kind, row.Model, row.SerialNumber, row.BranchId, row.Status, row.Version });
        }).RequireAuthorization(p => p.RequireRole(MarketingWriters.Split(',')));

        api.MapPost("/equipment/{id:long}/move", async (long id, TradeEquipmentMove x, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var ct = ctx.RequestAborted;
            var branches = await Branches(ctx, db);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, "dist-equipment-id:" + id, ct);
            var row = await db.Set<TradeEquipment>().SingleOrDefaultAsync(e => e.Id == id && (branches == null || branches.Contains(e.BranchId)), ct);
            if (row is null) return Results.NotFound();
            if (row.Version != x.Version) throw new BusinessException("Оборудование изменено другим пользователем. Обновите страницу.", 409);
            var previous = (row.Status, row.CustomerId);
            var reason = Optional(x.Reason, 500);
            switch (x.Action)
            {
                case "install":
                    if (row.Status != "in_stock") throw new BusinessException("Установить можно только оборудование со склада.", 409);
                    var date = x.Date ?? Local.Today;
                    if (date > Local.Today || date < Local.Today.AddYears(-1)) throw new BusinessException("Проверьте дату установки.", 400);
                    if (x.CustomerId is not { } customer || !await db.Set<PartnerProfile>().AnyAsync(p => p.CounterpartyId == customer && p.IsCustomer && p.Status == "active" && p.Counterparty.Active, ct))
                        throw new BusinessException("Клиент не найден или не активен.", 400);
                    (row.Status, row.CustomerId, row.InstalledOn) = ("installed", customer, date);
                    break;
                case "return":
                case "repair":
                    if (row.Status is not ("installed" or "repair" or "in_stock") || row.Status == (x.Action == "return" ? "in_stock" : "repair"))
                        throw new BusinessException("Недопустимая смена состояния оборудования.", 409);
                    (row.Status, row.CustomerId, row.InstalledOn) = (x.Action == "return" ? "in_stock" : "repair", null, null);
                    break;
                case "write_off":
                    if (row.Status is "installed" or "written_off") throw new BusinessException("Списать можно только оборудование на складе или в ремонте.", 409);
                    if (reason is null) throw new BusinessException("Укажите причину списания.", 400);
                    row.Status = "written_off";
                    break;
                default: throw new BusinessException("Неизвестное действие с оборудованием.", 400);
            }
            if (reason is not null) row.Note = reason;
            row.Version++; row.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.Add(ctx.UserId(), "dist_equipment_" + x.Action, "trade_equipment", row.Id,
                new { row.Code, from = previous.Status, to = row.Status, previousCustomer = previous.CustomerId, row.CustomerId, row.InstalledOn, reason }, new AuditScope(BranchId: row.BranchId, Reason: reason));
            await tx.CommitAsync(ct);
            return Results.Ok(new { row.Id, row.Code, row.Status, row.CustomerId, row.InstalledOn, row.Version });
        }).RequireAuthorization(p => p.RequireRole(MarketingWriters.Split(',')));
    }
}
