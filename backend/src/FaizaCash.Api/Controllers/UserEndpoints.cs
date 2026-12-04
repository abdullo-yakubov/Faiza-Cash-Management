using Microsoft.Extensions.Options;
using FaizaDistribution.Infrastructure.Settings;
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
static string? NormalizeEmail(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

static void MapUser(WebApplication app, IConfiguration configuration)
{
app.MapGet("/api/users", [Authorize(Roles = Admin)] async (CashDb db, int page = 1, int pageSize = 25, string? q = null) =>
    q?.Length > 160 || q?.Contains('\0') == true ? Results.Problem("Некорректный поисковый запрос.", statusCode: 400) : await Paged(db.Users.Include(x => x.UserRoles).ThenInclude(x => x.Role).Where(x => q == null || x.Login.Contains(q) || x.FullName.Contains(q) || (x.Email ?? "").Contains(q) || (x.EmployeeCode ?? "").Contains(q)).OrderBy(x => x.Login), page, pageSize, x => x.Public()));
app.MapPost("/api/users", [Authorize(Roles = Admin)] async (UserInput input, HttpContext ctx, CashDb db, Audit audit) =>
{
    if (input.Roles is null || string.IsNullOrWhiteSpace(input.Login) || input.Login.Trim().Length>80 || input.Login.Contains('\0') || string.IsNullOrWhiteSpace(input.FullName) || input.FullName.Trim().Length>160 || input.FullName.Contains('\0') || !Password.Valid(input.Password) || input.Password!.Length>256) return Results.Problem("Проверьте логин, имя и пароль.", statusCode: 400);
    var login = input.Login.Trim().ToLowerInvariant();
    var email = NormalizeEmail(input.Email);
    if (email is not null && !RecoveryMail.IsMailbox(email)) return Results.Problem("Укажите корректный рабочий адрес электронной почты.", statusCode: 400);
    // Логин и почта используются для входа одним полем, поэтому не должны совпадать у разных сотрудников.
    if (await db.Users.AnyAsync(x => x.Login == login || x.Email == login || (email != null && (x.Email == email || x.Login == email)))) return Results.Problem("Логин или адрес почты уже занят.", statusCode: 409);
    var roles = await db.Roles.Where(x => input.Roles.Contains(x.Code)).ToListAsync();
    if (input.Roles.Count==0 || roles.Count != input.Roles.Distinct().Count()) return Results.Problem("Неизвестная роль.", statusCode: 400);
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var u = new User { Login = login, Email = email, FullName = input.FullName.Trim(), PasswordHash = Password.Hash(input.Password!), MustChangePassword = input.MustChangePassword, EmployeeCode = await Numbers.Employee(db, ctx.RequestAborted) };
    u.UserRoles = roles.Select(x => new UserRole { Role = x }).ToList(); db.Users.Add(u); await db.SaveChangesAsync(); await audit.Add(ctx.UserId(), "user_created", "user", null, new { u.Login, u.EmployeeCode, roles = roles.Select(x => x.Code) });
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.Created($"/api/users/{u.Id}", u.Public());
});
app.MapPatch("/api/users/{id:guid}", [Authorize(Roles = Admin)] async (Guid id, UserPatch input, CashDb db, HttpContext ctx, Audit audit) =>
{
    if(id==ctx.UserId() && (input.Active==false || input.Roles!=null&&!input.Roles.Contains(Admin))) return Results.Problem("Нельзя отключить собственную административную учётную запись.",statusCode:400);
    await using var tx=await db.Database.BeginTransactionAsync();
    var u = await db.Users.Include(x => x.UserRoles).SingleOrDefaultAsync(x => x.Id == id); if (u is null) return Results.NotFound();
    var beforeName=u.FullName;var beforeActive=u.Active;var beforeEmail=u.Email;var beforeRoles=await db.UserRoles.Where(x=>x.UserId==id).Select(x=>x.Role.Code).OrderBy(x=>x).ToArrayAsync();
    if(input.FullName is not null && (string.IsNullOrWhiteSpace(input.FullName)||input.FullName.Trim().Length>160||input.FullName.Contains('\0'))) return Results.Problem("Укажите имя пользователя длиной до 160 символов.",statusCode:400);
    if(input.Email is not null || input.ClearEmail)
    {
        var email=input.ClearEmail?null:NormalizeEmail(input.Email);
        if(email is not null && !RecoveryMail.IsMailbox(email)) return Results.Problem("Укажите корректный рабочий адрес электронной почты.",statusCode:400);
        if(email is not null && await db.Users.AnyAsync(x=>x.Id!=id&&(x.Email==email||x.Login==email))) return Results.Problem("Адрес почты уже занят.",statusCode:409);
        u.Email=email;
    }
    if (input.FullName is not null) u.FullName = input.FullName.Trim(); if (input.Active.HasValue) u.Active = input.Active.Value;
    if (input.Roles is not null) { var rs = await db.Roles.Where(x => input.Roles.Contains(x.Code)).ToListAsync(); if (input.Roles.Count==0 || rs.Count != input.Roles.Distinct().Count()) return Results.Problem("Неизвестная роль.", statusCode: 400); u.UserRoles.RemoveAll(x=>!rs.Any(r=>r.Id==x.RoleId)); foreach(var role in rs) if(!u.UserRoles.Any(x=>x.RoleId==role.Id)) u.UserRoles.Add(new UserRole {UserId=id,RoleId=role.Id}); }
    await db.SaveChangesAsync();
    var changes=new Dictionary<string,object>();
    if(beforeName!=u.FullName)changes["FullName"]=new {before=beforeName,after=u.FullName};
    if(beforeActive!=u.Active)changes["Active"]=new {before=beforeActive,after=u.Active};
    if(beforeEmail!=u.Email)changes["Email"]=new {before=beforeEmail is null?null:"***",after=u.Email is null?null:"***"};
    var afterRoles=input.Roles?.Distinct().OrderBy(x=>x).ToArray()??beforeRoles;
    if(!beforeRoles.SequenceEqual(afterRoles))changes["Roles"]=new {before=beforeRoles,after=afterRoles};
    // Блокировка сотрудника или изменение его ролей завершает все его сеансы сразу.
    await audit.Add(ctx.UserId(),"user_updated","user",null,new{id,changes});
    if(changes.ContainsKey("Roles")||changes.ContainsKey("Active"))
    {
        var reason=changes.ContainsKey("Active")&&!u.Active?"user_blocked":"roles_changed";
        await Sessions.RevokeAll(db,u,reason,ctx.RequestAborted);
        await audit.Add(ctx.UserId(),"user_sessions_revoked","user",null,new{userId=id,reason});
    }await tx.CommitAsync();return Results.NoContent();
});
// Устаревший сценарий: администратор задаёт временный пароль сам. Оставлен для совместимости интерфейса,
// в рабочей среде отключается настройкой Security:AllowAdminPasswordSet=false (используйте password-reset-link).
app.MapPost("/api/users/{id:guid}/password-reset", [Authorize(Roles = Admin)] async (Guid id, PasswordResetInput input, CashDb db, HttpContext ctx, Audit audit, IOptions<SecuritySettings> security) =>
{
    if(!security.Value.AdminCanSetPassword)return Results.Problem("Администратор не задаёт пароль сотрудника. Используйте одноразовую ссылку сброса.",statusCode:410,extensions:new Dictionary<string,object?>{["code"]="use_reset_link"});
    if(!Password.Valid(input.NewPassword)||input.NewPassword!.Length>256)return Results.Problem("Пароль должен содержать от 10 до 256 символов, буквы и цифры.",statusCode:400);
    await using var tx=await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var user=await db.Users.FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ctx.RequestAborted);
    if(user is null)return Results.NotFound();
    user.PasswordHash=Password.Hash(input.NewPassword!);
    user.MustChangePassword=true;
    await Sessions.RevokeAll(db,user,"admin_password_reset",ctx.RequestAborted);
    await audit.Add(ctx.UserId(),"user_password_reset","user",null,new{userId=id});
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.NoContent();
});
// Сброс через администратора: после проверки личности сотрудника администратор подтверждает действие своим
// паролем и получает одноразовую ссылку (или она уходит на рабочую почту). Пароль задаёт только сам сотрудник.
app.MapPost("/api/users/{id:guid}/password-reset-link", [Authorize(Roles = Admin)] async (Guid id, IdentityConfirmInput? input, CashDb db, HttpContext ctx, Audit audit, RecoveryLinks links, RecoveryMail mail) =>
{
    var reason=input?.Reason?.Trim();
    var admin=await db.Users.AsNoTracking().SingleAsync(x=>x.Id==ctx.UserId(),ctx.RequestAborted);
    if(!CheckPassword(input?.Password,admin))
    {
        await audit.Add(ctx.UserId(),"user_password_reset_denied","user",null,new{userId=id},new AuditScope(Result:"denied"));
        return Results.Problem("Подтвердите действие своим паролем.",statusCode:400,extensions:new Dictionary<string,object?>{["code"]="identity_confirmation_required"});
    }
    if(string.IsNullOrEmpty(reason)||reason.Length>500||reason.Contains('\0'))return Results.Problem("Укажите основание сброса (до 500 символов).",statusCode:400);
    if(id==ctx.UserId())return Results.Problem("Собственный пароль меняется в настройках.",statusCode:400);
    var user=await db.Users.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ctx.RequestAborted);
    if(user is null)return Results.NotFound();
    if(!user.Active)return Results.Problem("Учётная запись заблокирована.",statusCode:409);
    var emailed=user.Email is not null&&mail.Enqueue(new MailJob("admin_reset",UserId:id));
    await audit.Add(ctx.UserId(),"user_password_reset_link","user",null,new{userId=id,delivery=emailed?"email":"manual"},new AuditScope(Reason:reason));
    ctx.Response.Headers.CacheControl="no-store";
    if(emailed)return Results.Ok(new{delivery="email",expiresAt=DateTimeOffset.UtcNow.Add(RecoveryLinks.AdminLifetime)});
    var token=links.Issue(user.Id,user.PasswordHash,RecoveryLinks.AdminLifetime);
    return Results.Ok(new{delivery="manual",token,link=mail.Configured?mail.ResetLink(token).ToString():null,expiresAt=DateTimeOffset.UtcNow.Add(RecoveryLinks.AdminLifetime)});
}).RequireRateLimiting(RateLimitPolicies.Password);
app.MapGet("/api/users/{id:guid}/sessions", [Authorize(Roles = Admin)] async (Guid id, CashDb db, HttpContext ctx) =>
{
    var org=await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
    var now=DateTime.UtcNow;
    var rows=await db.Sessions.AsNoTracking().Where(x=>x.UserId==id&&x.RevokedAt==null&&x.AbsoluteExpiresAt>now).OrderByDescending(x=>x.LastActivityAt).ToListAsync(ctx.RequestAborted);
    return Results.Ok(rows.Select(x=>Sessions.View(x,null,org.IdleLockMinutes,now)));
});
app.MapDelete("/api/users/{id:guid}/sessions", [Authorize(Roles = Admin)] async (Guid id, CashDb db, HttpContext ctx, Audit audit) =>
{
    await using var tx=await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var user=await LockUser(db,id,ctx.RequestAborted);
    if(user is null)return Results.NotFound();
    await Sessions.RevokeAll(db,user,"revoked_by_admin",ctx.RequestAborted);
    await audit.Add(ctx.UserId(),"user_sessions_revoked","user",null,new{userId=id});
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.NoContent();
});
// Минимальный список для выбора ответственного: без логинов, ролей и других данных учётной записи.
app.MapGet("/api/representatives", [Authorize(Roles = Admin + "," + Accountant + "," + Manager)] async (CashDb db) =>
    Results.Ok(await db.Users.AsNoTracking().Where(x => x.Active).OrderBy(x => x.FullName).Select(x => new { x.Id, x.FullName }).ToListAsync()));
app.MapGet("/api/roles", [Authorize] async (CashDb db) => Results.Ok(await db.Roles.AsNoTracking().OrderBy(x => x.Code).ToListAsync()));

app.MapGet("/api/access", [Authorize(Roles=Admin)] async(CashDb db)=>Results.Ok(await db.CashAccess.ToListAsync()));
app.MapPost("/api/access", [Authorize(Roles=Admin)] async(AccessInput x,HttpContext ctx,CashDb db,Audit audit)=>
{
    if(!await db.Users.AnyAsync(u=>u.Id==x.UserId)||!await db.Cashboxes.AnyAsync(c=>c.Id==x.CashboxId))return Results.Problem("Пользователь или касса не найдены.",statusCode:400);
    await using var tx=await db.Database.BeginTransactionAsync();
    if(!await db.CashAccess.AnyAsync(a=>a.UserId==x.UserId&&a.CashboxId==x.CashboxId))
    {
        db.CashAccess.Add(new(){UserId=x.UserId,CashboxId=x.CashboxId});
        await db.SaveChangesAsync();
        await audit.Add(ctx.UserId(),"cash_access_granted","CashAccess",x.CashboxId,new{ x.UserId,x.CashboxId },new AuditScope(CashboxId:x.CashboxId));
    }
    await tx.CommitAsync();
    return Results.NoContent();
});
app.MapDelete("/api/access/{userId:guid}/{cashboxId:long}", [Authorize(Roles=Admin)] async(Guid userId,long cashboxId,HttpContext ctx,CashDb db,Audit audit)=>
{
    await using var tx=await db.Database.BeginTransactionAsync();
    var access=await db.CashAccess.SingleOrDefaultAsync(a=>a.UserId==userId&&a.CashboxId==cashboxId);
    if(access is not null)
    {
        db.CashAccess.Remove(access);
        await db.SaveChangesAsync();
        await audit.Add(ctx.UserId(),"cash_access_revoked","CashAccess",cashboxId,new{UserId=userId,CashboxId=cashboxId},new AuditScope(CashboxId:cashboxId));
    }
    await tx.CommitAsync();
    return Results.NoContent();
});
}
}
