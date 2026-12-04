using System.Data;
using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Infrastructure.Services.Distribution;

/// <summary>
/// Логистика V10: автопарк, водители, рейсы доставки и расходы ТС. Отгрузка попадает в рейс только своего филиала;
/// вес рейса не превышает грузоподъёмность, охлаждаемый товар — только рефрижератором (<see cref="TripRules"/>).
/// Рейс завершается, когда каждая его отгрузка доставлена или возвращена. Координаты GPS не моделируются.
/// </summary>
public sealed partial class LogisticsService(CashDb db, ICashboxAccess access, Audit audit)
{
    static readonly string[] ExpenseKinds = ["fuel", "maintenance", "repair", "other"];

    public static object View(DeliveryTrip t) => new { t.Id, t.Number, t.BranchId, t.Date, t.VehicleId, t.DriverId, t.Status, t.Route, t.StartOdometer, t.EndOdometer, t.Note, t.StartedAt, t.CompletedAt, t.CreatedAt };
    public static object View(VehicleExpense e) => new { e.Id, e.VehicleId, e.TripId, e.Kind, e.Status, e.Date, e.Amount, e.Liters, e.Odometer, e.Description, e.OperationId, e.BankTransactionId, e.CreatedAt };

    static void RequireBranch(long[]? branches, long branchId)
    {
        if (branches is not null && !branches.Contains(branchId)) throw new BusinessException("Нет доступа к филиалу.", 403);
    }

    public async Task<Vehicle> SaveVehicle(long? id, VehicleInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var plate = Regex.Replace(x.PlateNumber?.Trim().ToUpperInvariant() ?? "", @"\s+", " ");
        if (!PlatePattern().IsMatch(plate)) throw new BusinessException("Госномер — от 4 до 20 букв, цифр, пробелов и дефисов.", 400);
        var model = DistributionText.Required(x.Model, 120, "Укажите марку и модель (до 120 символов).");
        if (!Quantity.IsValid(x.CapacityKg)) throw new BusinessException("Грузоподъёмность — положительное число килограммов.", 400);
        RequireBranch(branches, x.BranchId);
        if (!await db.Branches.AnyAsync(b => b.Id == x.BranchId && b.Active, ct)) throw new BusinessException("Филиал не найден.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        Vehicle vehicle;
        if (id is null) db.Vehicles.Add(vehicle = new Vehicle());
        else
        {
            vehicle = await db.Vehicles.SingleOrDefaultAsync(v => v.Id == id, ct) ?? throw new BusinessException("Автомобиль не найден.", 404);
            RequireBranch(branches, vehicle.BranchId);
            if (x.CapacityKg < vehicle.CapacityKg && await db.DeliveryTrips.AnyAsync(t => t.VehicleId == vehicle.Id && (t.Status == "planned" || t.Status == "loading" || t.Status == "in_progress"), ct))
                throw new BusinessException("Нельзя уменьшить грузоподъёмность автомобиля с незавершёнными рейсами.", 409);
        }
        (vehicle.BranchId, vehicle.PlateNumber, vehicle.Model, vehicle.CapacityKg, vehicle.Refrigerated, vehicle.Active) = (x.BranchId, plate, model, x.CapacityKg, x.Refrigerated, x.Active ?? true);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, id is null ? "vehicle_created" : "vehicle_updated", "vehicle", vehicle.Id, new { vehicle.PlateNumber, vehicle.CapacityKg, vehicle.Refrigerated, vehicle.Active }, new AuditScope(BranchId: vehicle.BranchId));
        await tx.CommitAsync(ct);
        return vehicle;
    }

    public async Task<Driver> SaveDriver(long? id, DriverInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var name = DistributionText.Required(x.FullName, 160, "Укажите ФИО водителя (до 160 символов).");
        var license = x.LicenseNumber?.Trim().ToUpperInvariant() ?? "";
        if (!LicensePattern().IsMatch(license)) throw new BusinessException("Номер водительского удостоверения — от 5 до 40 букв и цифр.", 400);
        var phone = DistributionText.Optional(x.Phone, 40);
        RequireBranch(branches, x.BranchId);
        if (!await db.Branches.AnyAsync(b => b.Id == x.BranchId && b.Active, ct)) throw new BusinessException("Филиал не найден.", 400);
        if (x.UserId is { } user && !await db.Users.AnyAsync(u => u.Id == user && u.Active, ct)) throw new BusinessException("Сотрудник не найден.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        Driver driver;
        if (id is null) db.Drivers.Add(driver = new Driver());
        else
        {
            driver = await db.Drivers.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new BusinessException("Водитель не найден.", 404);
            RequireBranch(branches, driver.BranchId);
        }
        (driver.BranchId, driver.FullName, driver.Phone, driver.LicenseNumber, driver.UserId, driver.Active) = (x.BranchId, name, phone, license, x.UserId, x.Active ?? true);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, id is null ? "driver_created" : "driver_updated", "driver", driver.Id, new { driver.FullName, driver.Active }, new AuditScope(BranchId: driver.BranchId));
        await tx.CommitAsync(ct);
        return driver;
    }

    public async Task<(DeliveryTrip Trip, bool Created)> CreateTrip(DeliveryTripInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date < today.AddDays(-7) || x.Date > today.AddDays(60)) throw new BusinessException("Проверьте дату рейса и ключ запроса.", 400);
        var route = DistributionText.Optional(x.Route, 500);
        var note = DistributionText.Optional(x.Note, 500);
        var saved = await db.DeliveryTrips.AsNoTracking().SingleOrDefaultAsync(t => t.CreatedBy == actor && t.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.Date == x.Date && saved.VehicleId == x.VehicleId && saved.DriverId == x.DriverId ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(v => v.Id == x.VehicleId && v.Active, ct) ?? throw new BusinessException("Автомобиль не найден или неактивен.", 400);
        var driver = await db.Drivers.AsNoTracking().SingleOrDefaultAsync(d => d.Id == x.DriverId && d.Active, ct) ?? throw new BusinessException("Водитель не найден или неактивен.", 400);
        RequireBranch(branches, vehicle.BranchId);
        if (driver.BranchId != vehicle.BranchId) throw new BusinessException("Автомобиль и водитель должны быть из одного филиала.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // Один автомобиль и один водитель — не больше одного незавершённого рейса в день (сериализация advisory-блокировкой).
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"trip:" + x.Date.DayNumber}, 0))", ct);
        if (await db.DeliveryTrips.AnyAsync(t => t.Date == x.Date && (t.VehicleId == vehicle.Id || t.DriverId == driver.Id) && t.Status != "completed" && t.Status != "cancelled", ct))
            throw new BusinessException("У автомобиля или водителя уже есть незавершённый рейс на эту дату.", 409);
        var trip = new DeliveryTrip
        {
            Number = $"TRP-{x.Date.Year}-{await Numbers.Next(db, "dist:trip", x.Date.Year, ct):D6}", BranchId = vehicle.BranchId, Date = x.Date, VehicleId = vehicle.Id, DriverId = driver.Id,
            Route = route, Note = note, RequestKey = x.RequestKey, CreatedBy = actor
        };
        db.DeliveryTrips.Add(trip);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "trip_created", "trip", trip.Id, new { trip.Number, trip.VehicleId, trip.DriverId, trip.Date }, new AuditScope(BranchId: trip.BranchId));
        await tx.CommitAsync(ct);
        return (trip, true);
    }

    /// <summary>Добавляет отгрузку в рейс с проверкой грузоподъёмности и температурного режима под блокировкой рейса.</summary>
    public async Task<object> Assign(long tripId, long shipmentId, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var trip = await LockTrip(tripId, branches, ct);
        if (trip.Status is not ("planned" or "loading")) throw new BusinessException("Отгрузки добавляются только в рейс до выезда.", 409);
        var shipment = await db.Shipments.FromSqlInterpolated($"""SELECT * FROM "DistShipments" WHERE "Id" = {shipmentId} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Отгрузка не найдена.", 404);
        var branch = await db.Set<Warehouse>().Where(w => w.Id == shipment.WarehouseId).Select(w => w.BranchId).SingleAsync(ct);
        if (branch != trip.BranchId) throw new BusinessException("Отгрузка другого филиала.", 400);
        if (shipment.Status != "posted" || shipment.TripId is not null) throw new BusinessException("В рейс можно добавить только недоставленную отгрузку без рейса.", 409);
        var vehicle = await db.Vehicles.AsNoTracking().SingleAsync(v => v.Id == trip.VehicleId, ct);
        var load = await db.Shipments.Where(s => s.TripId == trip.Id).SumAsync(s => (decimal?)s.WeightKg, ct) ?? 0m;
        if (!TripRules.Fits(vehicle.CapacityKg, load + shipment.WeightKg))
            throw new BusinessException($"Перегруз: грузоподъёмность {vehicle.CapacityKg:0.###} кг, загрузка с этой отгрузкой {load + shipment.WeightKg:0.###} кг.", 409);
        var conditions = await db.ShipmentLines.Where(l => l.ShipmentId == shipment.Id).Join(db.Set<Product>(), l => l.ProductId, p => p.Id, (l, p) => p.StorageCondition).Distinct().ToListAsync(ct);
        if (!TripRules.ConditionAllowed(vehicle.Refrigerated, conditions)) throw new BusinessException("Охлаждаемый или замороженный товар перевозится только рефрижератором.", 409);
        shipment.TripId = trip.Id;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "trip_shipment_added", "trip", trip.Id, new { trip.Number, shipment = shipment.Number, loadKg = load + shipment.WeightKg }, new AuditScope(BranchId: trip.BranchId));
        await tx.CommitAsync(ct);
        return new { tripId = trip.Id, shipmentId = shipment.Id, loadKg = load + shipment.WeightKg, capacityKg = vehicle.CapacityKg };
    }

    public async Task Unassign(long tripId, long shipmentId, Guid actor, long[]? branches, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var trip = await LockTrip(tripId, branches, ct);
        if (trip.Status is not ("planned" or "loading")) throw new BusinessException("Состав рейса меняется только до выезда.", 409);
        var shipment = await db.Shipments.FromSqlInterpolated($"""SELECT * FROM "DistShipments" WHERE "Id" = {shipmentId} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (shipment is null || shipment.TripId != trip.Id) throw new BusinessException("Отгрузка не входит в рейс.", 404);
        shipment.TripId = null;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "trip_shipment_removed", "trip", trip.Id, new { trip.Number, shipment = shipment.Number }, new AuditScope(BranchId: trip.BranchId));
        await tx.CommitAsync(ct);
    }

    public async Task<DeliveryTrip> ChangeStatus(long tripId, TripStatusInput x, Guid actor, long[]? branches, CancellationToken ct)
    {
        var target = x.Status?.Trim().ToLowerInvariant() ?? "";
        var note = DistributionText.Optional(x.Note, 500);
        if (x.Odometer is < 0) throw new BusinessException("Показание одометра не может быть отрицательным.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var trip = await LockTrip(tripId, branches, ct);
        DocumentStates.Require("trip", trip.Status, target);
        switch (target)
        {
            case "in_progress":
                if (!await db.Shipments.AnyAsync(s => s.TripId == trip.Id, ct)) throw new BusinessException("В рейсе нет отгрузок.", 409);
                (trip.StartOdometer, trip.StartedAt) = (x.Odometer, DateTime.UtcNow);
                break;
            case "completed":
                if (await db.Shipments.AnyAsync(s => s.TripId == trip.Id && s.Status == "posted", ct))
                    throw new BusinessException("Завершить рейс можно, когда каждая отгрузка доставлена или возвращена.", 409);
                if (x.Odometer is { } end && trip.StartOdometer is { } start && end < start) throw new BusinessException("Конечный пробег меньше начального.", 400);
                (trip.EndOdometer, trip.CompletedAt) = (x.Odometer, DateTime.UtcNow);
                break;
            case "cancelled":
                await db.Shipments.Where(s => s.TripId == trip.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.TripId, (long?)null), ct);
                break;
        }
        trip.Status = target;
        if (note is not null) trip.Note = note;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "trip_" + target, "trip", trip.Id, new { trip.Number, x.Odometer, note }, new AuditScope(BranchId: trip.BranchId));
        await tx.CommitAsync(ct);
        return trip;
    }

    public async Task<(VehicleExpense Expense, bool Created)> AddExpense(VehicleExpenseInput x, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        var kind = x.Kind?.Trim().ToLowerInvariant() ?? "";
        var status = string.IsNullOrWhiteSpace(x.Status) ? "done" : x.Status.Trim().ToLowerInvariant();
        if (!ExpenseKinds.Contains(kind)) throw new BusinessException("Вид расхода: fuel, maintenance, repair или other.", 400);
        if (status is not ("done" or "planned") || status == "planned" && kind is not ("maintenance" or "repair")) throw new BusinessException("Запланировать можно только обслуживание или ремонт.", 400);
        if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || status == "done" && x.Date > today) throw new BusinessException("Проверьте дату и ключ запроса.", 400);
        if (!(status == "planned" ? Money.IsValidBalance(x.Amount) : Money.IsValid(x.Amount))) throw new BusinessException("Проверьте сумму расхода.", 400);
        if (x.Liters is { } liters && (kind != "fuel" || !Quantity.IsValid(liters))) throw new BusinessException("Литры указываются только для топлива и больше нуля.", 400);
        if (x.Odometer is < 0) throw new BusinessException("Показание одометра не может быть отрицательным.", 400);
        if (status == "planned" && (x.OperationId.HasValue || x.BankTransactionId.HasValue)) throw new BusinessException("Плановое обслуживание ещё не оплачено.", 400);
        var description = DistributionText.Required(x.Description, 500, "Укажите описание расхода (до 500 символов).");
        var saved = await db.VehicleExpenses.AsNoTracking().SingleOrDefaultAsync(e => e.CreatedBy == actor && e.RequestKey == x.RequestKey, ct);
        if (saved is not null)
            return saved.VehicleId == x.VehicleId && saved.Kind == kind && saved.Amount == x.Amount && saved.Date == x.Date ? (saved, false) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
        var vehicle = await db.Vehicles.AsNoTracking().SingleOrDefaultAsync(v => v.Id == x.VehicleId, ct) ?? throw new BusinessException("Автомобиль не найден.", 404);
        RequireBranch(branches, vehicle.BranchId);
        if (x.TripId is { } trip && !await db.DeliveryTrips.AnyAsync(t => t.Id == trip && t.VehicleId == vehicle.Id, ct)) throw new BusinessException("Рейс не относится к автомобилю.", 400);
        await PaymentLink.Require(db, access, actor, branches, x.OperationId, x.BankTransactionId, x.Amount, ct);
        var expense = new VehicleExpense
        {
            VehicleId = vehicle.Id, TripId = x.TripId, Kind = kind, Status = status, Date = x.Date, Amount = x.Amount, Liters = x.Liters, Odometer = x.Odometer, Description = description,
            OperationId = x.OperationId, BankTransactionId = x.BankTransactionId, RequestKey = x.RequestKey, CreatedBy = actor
        };
        db.VehicleExpenses.Add(expense);
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, "vehicle_expense_created", "vehicle_expense", expense.Id, new { expense.VehicleId, expense.Kind, expense.Status, expense.Amount, expense.OperationId, expense.BankTransactionId }, new AuditScope(BranchId: vehicle.BranchId));
        return (expense, true);
    }

    /// <summary>Плановое обслуживание выполнено (с фактической суммой и ссылкой на оплату) или отменено.</summary>
    public async Task<VehicleExpense> CloseMaintenance(long id, bool done, decimal? amount, long? operationId, long? bankTransactionId, string? note, Guid actor, long[]? branches, DateOnly today, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var expense = await db.VehicleExpenses.FromSqlInterpolated($"""SELECT * FROM "DistVehicleExpenses" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Расход не найден.", 404);
        var branch = await db.Vehicles.Where(v => v.Id == expense.VehicleId).Select(v => v.BranchId).SingleAsync(ct);
        RequireBranch(branches, branch);
        DocumentStates.Require("maintenance", expense.Status, done ? "done" : "cancelled");
        if (done)
        {
            var actual = amount ?? expense.Amount;
            if (!Money.IsValid(actual)) throw new BusinessException("Укажите фактическую сумму обслуживания.", 400);
            await PaymentLink.Require(db, access, actor, branches, operationId, bankTransactionId, actual, ct);
            (expense.Amount, expense.OperationId, expense.BankTransactionId, expense.Date) = (actual, operationId, bankTransactionId, expense.Date > today ? today : expense.Date);
        }
        expense.Status = done ? "done" : "cancelled";
        if (DistributionText.Optional(note, 500) is { } text) expense.Description = text;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, done ? "vehicle_maintenance_done" : "vehicle_maintenance_cancelled", "vehicle_expense", id, new { expense.Amount, expense.OperationId, expense.BankTransactionId }, new AuditScope(BranchId: branch));
        await tx.CommitAsync(ct);
        return expense;
    }

    async Task<DeliveryTrip> LockTrip(long id, long[]? branches, CancellationToken ct)
    {
        var trip = await db.DeliveryTrips.FromSqlInterpolated($"""SELECT * FROM "DistDeliveryTrips" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Рейс не найден.", 404);
        if (branches is not null && !branches.Contains(trip.BranchId)) throw new BusinessException("Рейс не найден.", 404);
        return trip;
    }

    [GeneratedRegex(@"^[A-Z0-9А-ЯЁ][A-Z0-9А-ЯЁ -]{3,19}$")]
    private static partial Regex PlatePattern();

    [GeneratedRegex(@"^[A-Z0-9А-ЯЁ]{5,40}$")]
    private static partial Regex LicensePattern();
}
