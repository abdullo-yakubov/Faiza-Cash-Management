using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services.Distribution;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

/// <summary>Закрытие планового обслуживания: выполнено (сумма и оплата) или отменено.</summary>
public sealed record MaintenanceCloseInput(bool Done, decimal? Amount, long? OperationId, long? BankTransactionId, string? Note);

// Логистика V10 (Agent 02): автопарк, водители, рейсы, состав рейса и расходы ТС. Правила — в LogisticsService.
public static partial class DistributionApi
{
    private static void MapLogistics(RouteGroupBuilder api)
    {
        var write = Writers.Split(',');
        static IQueryable<T> InBranches<T>(IQueryable<T> query, long[]? branches, System.Linq.Expressions.Expression<Func<T, bool>> filter) => branches is null ? query : query.Where(filter);

        api.MapGet("/vehicles", async (HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            return Results.Ok(await InBranches(db.Vehicles.AsNoTracking(), branches, v => branches!.Contains(v.BranchId)).OrderBy(v => v.PlateNumber)
                .Select(v => new { v.Id, v.BranchId, v.PlateNumber, v.Model, v.CapacityKg, v.Refrigerated, v.Active }).ToListAsync(ctx.RequestAborted));
        }).RequireAuthorization(p => p.RequireRole(LogisticsReaders.Split(',')));
        api.MapPost("/vehicles", async (VehicleInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var v = await logistics.SaveVehicle(null, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return Results.Created($"/api/distribution/vehicles/{v.Id}", new { v.Id, v.BranchId, v.PlateNumber, v.Model, v.CapacityKg, v.Refrigerated, v.Active });
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));
        api.MapPut("/vehicles/{id:long}", async (long id, VehicleInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var v = await logistics.SaveVehicle(id, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return Results.Ok(new { v.Id, v.BranchId, v.PlateNumber, v.Model, v.CapacityKg, v.Refrigerated, v.Active });
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));

        api.MapGet("/drivers", async (HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            return Results.Ok(await InBranches(db.Drivers.AsNoTracking(), branches, d => branches!.Contains(d.BranchId)).OrderBy(d => d.FullName)
                .Select(d => new { d.Id, d.BranchId, d.FullName, d.Phone, d.LicenseNumber, d.UserId, d.Active }).ToListAsync(ctx.RequestAborted));
        }).RequireAuthorization(p => p.RequireRole(LogisticsReaders.Split(',')));
        api.MapPost("/drivers", async (DriverInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var d = await logistics.SaveDriver(null, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return Results.Created($"/api/distribution/drivers/{d.Id}", new { d.Id, d.BranchId, d.FullName, d.Phone, d.LicenseNumber, d.UserId, d.Active });
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));
        api.MapPut("/drivers/{id:long}", async (long id, DriverInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var d = await logistics.SaveDriver(id, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return Results.Ok(new { d.Id, d.BranchId, d.FullName, d.Phone, d.LicenseNumber, d.UserId, d.Active });
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));

        api.MapGet("/trips", async (DateOnly? from, DateOnly? to, string? status, HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            var trips = await InBranches(db.DeliveryTrips.AsNoTracking(), branches, t => branches!.Contains(t.BranchId))
                .Where(t => (from == null || t.Date >= from) && (to == null || t.Date <= to) && (status == null || t.Status == status))
                .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).Take(500)
                .Select(t => new { trip = t, loadKg = t.Shipments.Sum(s => s.WeightKg), shipments = t.Shipments.Count, delivered = t.Shipments.Count(s => s.Status != "posted"), capacityKg = t.Vehicle.CapacityKg })
                .ToListAsync(ctx.RequestAborted);
            return Results.Ok(trips.Select(t => new { trip = LogisticsService.View(t.trip), t.loadKg, t.capacityKg, t.shipments, t.delivered }));
        }).RequireAuthorization(p => p.RequireRole(LogisticsReaders.Split(',')));
        api.MapPost("/trips", async (DeliveryTripInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var (trip, created) = await logistics.CreateTrip(input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/trips/{trip.Id}", LogisticsService.View(trip)) : Results.Ok(LogisticsService.View(trip));
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));
        api.MapPost("/trips/{id:long}/shipments/{shipmentId:long}", async (long id, long shipmentId, HttpContext ctx, CashDb db, LogisticsService logistics) =>
            Results.Ok(await logistics.Assign(id, shipmentId, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted)))
            .RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));
        api.MapDelete("/trips/{id:long}/shipments/{shipmentId:long}", async (long id, long shipmentId, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            await logistics.Unassign(id, shipmentId, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted);
            return Results.NoContent();
        }).RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));
        api.MapPost("/trips/{id:long}/status", async (long id, TripStatusInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
            Results.Ok(LogisticsService.View(await logistics.ChangeStatus(id, input, ctx.UserId(), await Branches(ctx, db), ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole(LogisticsWriters.Split(',')));

        api.MapGet("/vehicle-expenses", async (long? vehicleId, DateOnly? from, DateOnly? to, HttpContext ctx, CashDb db) =>
        {
            var branches = await Branches(ctx, db);
            var rows = await InBranches(db.VehicleExpenses.AsNoTracking(), branches, e => branches!.Contains(e.Vehicle.BranchId))
                .Where(e => (vehicleId == null || e.VehicleId == vehicleId) && (from == null || e.Date >= from) && (to == null || e.Date <= to))
                .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).Take(1000).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new
            {
                items = rows.Select(LogisticsService.View),
                totals = rows.Where(e => e.Status == "done").GroupBy(e => e.Kind).Select(g => new { kind = g.Key, amount = g.Sum(e => e.Amount), liters = g.Sum(e => e.Liters ?? 0) })
            });
        }).RequireAuthorization(p => p.RequireRole(LogisticsReaders.Split(',')));
        api.MapPost("/vehicle-expenses", async (VehicleExpenseInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
        {
            var (expense, created) = await logistics.AddExpense(input, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted);
            return created ? Results.Created($"/api/distribution/vehicle-expenses/{expense.Id}", LogisticsService.View(expense)) : Results.Ok(LogisticsService.View(expense));
        }).RequireAuthorization(p => p.RequireRole([.. write, "accountant"]));
        api.MapPost("/vehicle-expenses/{id:long}/close", async (long id, MaintenanceCloseInput input, HttpContext ctx, CashDb db, LogisticsService logistics) =>
            Results.Ok(LogisticsService.View(await logistics.CloseMaintenance(id, input.Done, input.Amount, input.OperationId, input.BankTransactionId, input.Note, ctx.UserId(), await Branches(ctx, db), Local.Today, ctx.RequestAborted))))
            .RequireAuthorization(p => p.RequireRole([.. write, "accountant"]));
    }
}
