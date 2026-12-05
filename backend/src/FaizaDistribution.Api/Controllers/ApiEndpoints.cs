using FaizaDistribution.Api.Settings;
using FaizaDistribution.Domain;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using FaizaDistribution.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
const string Admin = "admin", Accountant = "accountant", Manager = "manager", Auditor = "auditor", Cashier = "cashier";
public static void MapCashApi(this WebApplication app, IConfiguration configuration)
{
    app.MapReports(); app.MapAudit(); app.MapDirectories();
    MapSystem(app, configuration);
    MapTwoFactor(app);
    MapShiftReport(app);
    MapRepresentativeReport(app, configuration);
    MapRepresentativePdf(app);
    MapAuth(app);
    MapProfile(app);
    MapUser(app, configuration);
    MapReference(app, configuration);
    MapOpening(app);
    MapShift(app, configuration);
    MapTransfer(app, configuration);
    MapSettlement(app, configuration);
    MapReceipt(app, configuration);
    MapOperation(app, configuration);
    MapDashboard(app, configuration);
    MapAnalytics(app);
    MapAutomation(app);
    MapApproval(app);
    MapFinance(app);
    MapSecurity(app, configuration);
    app.MapDistributionApi();
}

    static async Task<IResult?> Validate(OperationInput x, CashDb db, CashOperation? previous=null)
    {
        if (x.Date==DateOnly.MinValue || x.Description?.Length>1000 || x.Description?.Contains('\0')==true || x.Type is not ("income" or "expense") || x.Amount <= 0 || x.Amount > 9999999999999999.99m || decimal.Round(x.Amount,2) != x.Amount || string.IsNullOrWhiteSpace(x.Description) || x.Date > Local.Today) return Results.Problem("Проверьте тип, дату, сумму и содержание.", statusCode: 400);
        var box = await db.Cashboxes.Include(c => c.Opening).SingleOrDefaultAsync(c => c.Id == x.CashboxId);
        if (box is null || !box.Active || (box.Opening is not null && x.Date < box.Opening.Date)) return Results.Problem("Касса недоступна для этой даты.", statusCode: 400);
        if(previous?.IsReversal==true)
        {
            if(x.CashboxId!=previous.CashboxId || x.Date!=previous.Date || x.Type!=previous.Type || x.Amount!=previous.Amount || x.CategoryId!=previous.CategoryId || x.CounterpartyId!=previous.CounterpartyId || x.DocumentTypeId!=previous.DocumentTypeId)
                return Results.Problem("Финансовые реквизиты сторно изменять нельзя.",statusCode:409);
            var original=await db.Operations.AsNoTracking().SingleOrDefaultAsync(o=>o.Id==previous.ReversalOfId);
            if(original is null || original.ReversalId.HasValue || !ReversalRules.MatchesOriginal(previous,original,Local.Today))
                return Results.Problem("Сторно не соответствует исходному документу.",statusCode:409);
            return null;
        }
        var previousCategory=previous?.CategoryId;var previousType=previous?.Type;var previousParty=previous?.CounterpartyId;
        if (!await db.Categories.AnyAsync(c => c.Id == x.CategoryId && (c.Active || c.Id==previousCategory&&c.Type==previousType) && c.Type == x.Type)) return Results.Problem("Укажите активную категорию нужного типа.", statusCode: 400);
        if (x.CounterpartyId.HasValue && !await db.Counterparties.AnyAsync(c => c.Id == x.CounterpartyId && (c.Active||c.Id==previousParty))) return Results.Problem("Контрагент не найден.", statusCode: 400);
        if (x.DocumentTypeId.HasValue && !await db.DocumentTypes.AnyAsync(c => c.Id == x.DocumentTypeId && c.Active)) return Results.Problem("Тип документа не найден.", statusCode: 400);
        return null;
    }
static Task CaptureDocumentSnapshot(CashDb db,CashOperation operation,CancellationToken cancellationToken) => DocumentSupport.CaptureSnapshot(db,operation,cancellationToken);
static object TransferView(CashTransfer x) => new { x.Id,x.Number,x.SourceCashboxId,x.TargetCashboxId,x.Date,x.Amount,x.Description,x.SourceOperationId,x.TargetOperationId,x.CreatedAt,status="posted" };
static async Task<IResult> Paged<T, R>(IQueryable<T> q, int page, int size, Func<T, R> map) { page = Math.Max(1, page); size = Math.Clamp(size, 1, 100); var count = await q.CountAsync(); var rows = await q.Skip((page - 1) * size).Take(size).ToListAsync(); return Results.Ok(new { page, pageSize = size, total = count, items = rows.Select(map) }); }
public static async Task Seed(CashDb db, SeedSettings seed, ILogger log)
{
    if(!await db.Organizations.AnyAsync()) { db.Organizations.Add(new()); await db.SaveChangesAsync(); }
    if (!await db.Currencies.AnyAsync()) { db.Currencies.Add(new Currency { Code = "TJS", Name = "Таджикский сомони" }); await db.SaveChangesAsync(); }
    // Справочник ролей дополняется недостающими (в т. ч. ERP-ролями V10.1) и на уже работающих базах.
    var knownRoles = await db.Roles.Select(x => x.Code).ToListAsync();
    var missingRoles = ErpRoles.Seed.Where(x => !knownRoles.Contains(x.Code)).Select(x => new Role { Code = x.Code, Name = x.Name }).ToList();
    if (missingRoles.Count > 0) { db.Roles.AddRange(missingRoles); await db.SaveChangesAsync(); }
    if (!await db.Users.AnyAsync())
    {
        var pass = seed.AdminPassword;
        if (Password.Valid(pass)) { var u = new User { Login = seed.AdminLogin, FullName = "Системный администратор", PasswordHash = Password.Hash(pass!), MustChangePassword = true }; u.UserRoles.Add(new UserRole { Role = await db.Roles.SingleAsync(x => x.Code == Admin) }); db.Users.Add(u); await db.SaveChangesAsync(); }
        else log.LogWarning("Первый администратор не создан. Задайте Seed__AdminPassword.");
    }
}
}
