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
static void MapReference(WebApplication app, IConfiguration configuration)
{
app.MapGet("/api/currencies", [Authorize] async (CashDb db) => Results.Ok(await db.Currencies.AsNoTracking().OrderBy(x => x.Code).ToListAsync()));
app.MapGet("/api/branches", [Authorize] async (HttpContext ctx, CashDb db, ICashboxAccess access, bool? active = null) => { var branchIds=await BranchScope.Allowed(ctx,db,access); return Results.Ok(await db.Branches.AsNoTracking().Where(x=>(branchIds==null||branchIds.Contains(x.Id))&&(!active.HasValue||x.Active==active)).OrderBy(x=>x.Name).ToListAsync(ctx.RequestAborted)); });
app.MapPost("/api/branches", [Authorize(Roles = Admin)] async (BranchInput x, CashDb db, Audit audit, HttpContext ctx) => { var code=x.Code?.Trim().ToUpperInvariant(); var name=x.Name?.Trim(); var city=x.City?.Trim(); if(string.IsNullOrWhiteSpace(code)||code.Length>24||string.IsNullOrWhiteSpace(name)||name.Length>160||string.IsNullOrWhiteSpace(city)||city.Length>100||code.Contains('\0')||name.Contains('\0')||city.Contains('\0')) return Results.BadRequest(); if(await db.Branches.AnyAsync(b=>b.Code==code)) return Results.Conflict(); var branch=new Branch{Code=code,Name=name,City=city}; db.Branches.Add(branch); await db.SaveChangesAsync(); await audit.Add(ctx.UserId(),"branch_created","branch",branch.Id,new{branch.Code,branch.City}); return Results.Created($"/api/branches/{branch.Id}",branch); });
app.MapPatch("/api/branches/{id:long}", [Authorize(Roles = Admin)] async (long id, BranchPatch x, CashDb db, Audit audit, HttpContext ctx) => { var branch=await db.Branches.FindAsync(id); if(branch is null)return Results.NotFound(); if(x.Name is not null){if(string.IsNullOrWhiteSpace(x.Name)||x.Name.Trim().Length>160)return Results.BadRequest();branch.Name=x.Name.Trim();} if(x.City is not null){if(string.IsNullOrWhiteSpace(x.City)||x.City.Trim().Length>100)return Results.BadRequest();branch.City=x.City.Trim();} if(x.Active.HasValue)branch.Active=x.Active.Value; await db.SaveChangesAsync(); await audit.Add(ctx.UserId(),"branch_updated","branch",id,new{x.Name,x.City,x.Active}); return Results.NoContent(); });
app.MapGet("/api/cashboxes", [Authorize] async (HttpContext ctx,CashDb db,ICashboxAccess access,bool? active = null, long? branchId = null) => {var allowed=await access.AllowedCashboxes(ctx.UserId(),ctx.RequestAborted);return Results.Ok(await db.Cashboxes.Include(x => x.Currency).Include(x=>x.Branch).Where(x => allowed.Contains(x.Id)&&(!active.HasValue || x.Active == active)&&(!branchId.HasValue||x.BranchId==branchId)).Select(x => new { x.Id, x.Code, x.Name, branchId=x.BranchId, branch=x.Branch.Name, city=x.Branch.City, currency = x.Currency.Code, x.BalanceLimit, x.Active, x.ResponsibleUserId, x.ArchivedAt }).ToListAsync());});
app.MapPost("/api/cashboxes", [Authorize(Roles = Admin)] async (CashboxInput x, HttpContext ctx, CashDb db, Audit audit) =>
{
    // Код можно не указывать: тогда он формируется автоматически по коду филиала (CASH-DSH-001).
    var manualCode = !string.IsNullOrWhiteSpace(x.Code);
    if ((manualCode && (x.Code!.Trim().Length>24 || !System.Text.RegularExpressions.Regex.IsMatch(x.Code.Trim(),"^[A-Za-z0-9-]+$"))) || string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length>160 || x.Name.Contains('\0') || x.BalanceLimit < 0 || !await db.Currencies.AnyAsync(c => c.Id == x.CurrencyId) || !await db.Branches.AnyAsync(b=>b.Id==x.BranchId&&b.Active)) return Results.Problem("Некорректные реквизиты кассы или филиала.", statusCode: 400);
    if(!await db.Currencies.AnyAsync(c=>c.Id==x.CurrencyId && c.Code==db.Organizations.Select(o=>o.Currency).First())) return Results.Problem("Касса должна использовать валюту организации.",statusCode:400);
    if(x.ResponsibleUserId is { } responsible && !await db.Users.AnyAsync(u=>u.Id==responsible&&u.Active)) return Results.Problem("Ответственный сотрудник не найден.",statusCode:400);
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var branch = await db.Branches.AsNoTracking().SingleAsync(b=>b.Id==x.BranchId, ctx.RequestAborted);
    var code = manualCode ? x.Code!.Trim().ToUpperInvariant() : await Numbers.Cashbox(db, branch, ctx.RequestAborted);
    if (await db.Cashboxes.AnyAsync(c => c.Code == code)) return Results.Problem("Код кассы уже существует.", statusCode: 409);
    var c = new Cashbox { Code = code, Name = x.Name.Trim(), BranchId=x.BranchId, CurrencyId = x.CurrencyId, BalanceLimit = x.BalanceLimit, ResponsibleUserId = x.ResponsibleUserId }; db.Cashboxes.Add(c); await db.SaveChangesAsync(); await audit.Add(ctx.UserId(), "cashbox_created", "cashbox", c.Id, new { c.Code, c.BranchId, c.ResponsibleUserId }, new AuditScope(CashboxId: c.Id, BranchId: c.BranchId));
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.Created($"/api/cashboxes/{c.Id}", new {c.Id,c.Code,c.Name,c.BranchId,c.Active,c.ResponsibleUserId});
});
app.MapPatch("/api/cashboxes/{id:long}", [Authorize(Roles = Admin)] async (long id, CashboxPatch x, CashDb db, Audit audit, HttpContext ctx) =>
{
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var c = await LockCashbox(db, id, ctx.RequestAborted); if (c is null) return Results.NotFound();
    var before=new{c.Name,c.Active,c.BalanceLimit,c.ResponsibleUserId};
    if(x.Name is not null && (string.IsNullOrWhiteSpace(x.Name)||x.Name.Trim().Length>160||x.Name.Contains('\0')))return Results.Problem("Укажите название кассы длиной до 160 символов.",statusCode:400);
    if(x.BalanceLimit<0)return Results.Problem("Лимит не может быть отрицательным.",statusCode:400);
    if(x.ResponsibleUserId is { } responsible && !await db.Users.AnyAsync(u=>u.Id==responsible&&u.Active)) return Results.Problem("Ответственный сотрудник не найден.",statusCode:400);
    // Касса с открытой сменой не отключается: сначала смену нужно закрыть со сверкой.
    if(x.Active==false && c.Active && await db.Shifts.AnyAsync(s=>s.CashboxId==id&&s.Status=="open",ctx.RequestAborted)) return Results.Problem("Сначала закройте открытую смену кассы.",statusCode:409,extensions:new Dictionary<string,object?>{["code"]="open_shift"});
    if (x.Name is not null) c.Name = x.Name.Trim();
    if (x.Active.HasValue) { c.ArchivedAt = x.Active.Value ? null : c.ArchivedAt ?? DateTime.UtcNow; c.Active = x.Active.Value; }
    if (x.BalanceLimit.HasValue) c.BalanceLimit = x.BalanceLimit;
    if (x.ResponsibleUserId.HasValue || x.ClearResponsible) c.ResponsibleUserId = x.ClearResponsible ? null : x.ResponsibleUserId;
    await audit.Add(ctx.UserId(),before.Active&&!c.Active?"cashbox_archived":"cashbox_updated","cashbox",id,new{before,after=new{c.Name,c.Active,c.BalanceLimit,c.ResponsibleUserId}});
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.NoContent();
});
app.MapGet("/api/cashboxes/{id:long}/balance", [Authorize] async (long id, DateOnly? date,HttpContext ctx,IBalanceService balances,ICashboxAccess access) => {await access.Require(ctx.UserId(),id,ctx.RequestAborted);var day=date??Local.Today;return Results.Ok(new BalanceDto(id,day,await balances.AtAsync(id,day,ctx.RequestAborted)));});

app.MapGet("/api/categories", [Authorize] async (CashDb db, string? type, string? q) =>
{
    if(type is not null&&type is not ("income" or "expense"))return Results.Problem("Недопустимое направление категории.",statusCode:400);
    if(q?.Length>160||q?.Contains('\0')==true)return Results.Problem("Некорректный поисковый запрос.",statusCode:400);
    return Results.Ok(await db.Categories.Where(x=>(type==null||x.Type==type)&&(q==null||x.Name.Contains(q))).OrderBy(x=>x.Name).ToListAsync());
});
app.MapGet("/api/counterparties", [Authorize] async (CashDb db, string? q) =>
{
    if(q?.Length>160||q?.Contains('\0')==true)return Results.Problem("Некорректный поисковый запрос.",statusCode:400);
    return Results.Ok(await db.Counterparties.Where(x=>q==null||x.Name.Contains(q)).OrderBy(x=>x.Name).ToListAsync());
});

app.MapGet("/api/document-types", [Authorize] async (CashDb db) => Results.Ok(await db.DocumentTypes.OrderBy(x => x.Name).ToListAsync()));
app.MapPost("/api/document-types", [Authorize(Roles = Admin + "," + Accountant)] async (DocumentTypeInput x, CashDb db) =>
{
    var code=x.Code?.Trim().ToUpperInvariant();var name=x.Name?.Trim();
    if(string.IsNullOrEmpty(code)||code.Length>24||code.Contains('\0')||string.IsNullOrEmpty(name)||name.Length>160||name.Contains('\0'))
        return Results.Problem("Укажите код длиной до 24 символов и название длиной до 160 символов.",statusCode:400);
    db.DocumentTypes.Add(new(){Code=code,Name=name});
    try { await db.SaveChangesAsync(); }
    catch(DbUpdateException error) when(error.InnerException is PostgresException { SqlState:PostgresErrorCodes.UniqueViolation,ConstraintName:"IX_DocumentTypes_NormalizedCode" })
    {
        return Results.Problem("Код вида документа уже существует.",statusCode:409);
    }
    return Results.NoContent();
});

app.MapGet("/api/settings", [Authorize] async (CashDb db)=>Results.Ok(await db.Organizations.SingleAsync()));

app.MapPut("/api/settings", [Authorize(Roles=Admin)] async (OrganizationInput x,CashDb db,Audit audit,HttpContext ctx)=> { if(string.IsNullOrWhiteSpace(x.Name)||x.Name.Trim().Length>160||x.Name.Contains('\0')||string.IsNullOrWhiteSpace(x.Currency)||x.Currency.Length!=3||!x.Currency.All(char.IsAsciiLetter)||x.Currency.Contains('\0'))return Results.BadRequest();var org=await db.Organizations.SingleAsync();if(org.Currency!=x.Currency&&await db.Operations.AnyAsync())return Results.Problem("Валюта не меняется после начала учёта.",statusCode:409);var before=new{org.Name,org.Currency};org.Name=x.Name.Trim();org.Currency=x.Currency.ToUpperInvariant();var currency=await db.Currencies.FirstAsync();currency.Code=org.Currency;await audit.Add(ctx.UserId(),"settings_updated","organization",org.Id,new{before,after=new{org.Name,org.Currency}});return Results.NoContent(); });
}
}
