using Microsoft.Extensions.Options;
using FaizaDistribution.Infrastructure.Settings;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;
namespace FaizaDistribution.Api.Middleware;

public sealed class AccessMiddleware(RequestDelegate next)
{
    /// <summary>Маршруты, доступные заблокированному сеансу: состояние, разблокировка и выход.</summary>
    private static readonly string[] FinancialPrefixes = ["/api/operations", "/api/shifts", "/api/transfers", "/api/settlements", "/api/representative-receipts", "/api/approvals"];
    private static readonly string[] LockedAllowed = ["/api/auth/session", "/api/auth/unlock", "/api/auth/logout", "/api/auth/me", "/api/time"];

    private static Task Deny(HttpContext c, int status, string detail, string code) =>
        Results.Problem(detail, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code }).ExecuteAsync(c);

    public async Task InvokeAsync(HttpContext c, CashDb db, IOptions<SecuritySettings> security)
    {
        if(c.User.Identity?.IsAuthenticated != true) { await next(c); return; }
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u=>u.Id==c.UserId());
        if(user == null || !user.Active || (c.User.FindFirst("session_version")?.Value ?? "0") != user.SessionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)) { await Deny(c,401,"Сеанс недействителен. Выполните вход.","session_revoked"); return; }
        // Read current roles: disabling a role takes effect before JWT expiry.
        var roles = await db.UserRoles.Where(x=>x.UserId==user.Id).Select(x=>x.Role.Code).ToListAsync();
        if(c.User.FindAll(System.Security.Claims.ClaimTypes.Role).Any(x=>!roles.Contains(x.Value))) { await Deny(c,401,"Сеанс недействителен. Выполните вход.","session_revoked"); return; }

        // Состояние сеанса проверяется на сервере: отозванный, просроченный или заблокированный сеанс не изменяет данные.
        var sid = c.SessionId();
        var session = sid is null ? null : await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==sid);
        var now = DateTime.UtcNow;
        if(session is null || session.UserId!=user.Id || !Sessions.IsAlive(session,now)) { await Deny(c,401,"Сеанс завершён. Выполните вход.","session_revoked"); return; }
        var path=(c.Request.Path.Value ?? "").TrimEnd('/');
        if(path.Length==0)path="/";
        var idle = await db.Organizations.AsNoTracking().Select(x=>x.IdleLockMinutes).SingleAsync();
        if(Sessions.IsLocked(session,idle,now))
        {
            if(session.LockedAt is null)
            {
                // Простой дольше интервала: сеанс блокируется на сервере тем же моментом, что и в браузере.
                var lockedAt = session.LastActivityAt.AddMinutes(idle);
                if(await db.Sessions.Where(x=>x.Id==session.Id&&x.LockedAt==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LockedAt,lockedAt))>0)
                    await new Audit(db).Add(user.Id,"session_locked","user",null,new{sessionId=session.Id,manual=false});
            }
            if(!LockedAllowed.Any(x=>string.Equals(path,x,StringComparison.OrdinalIgnoreCase))) { await Deny(c,423,"Рабочее место заблокировано. Подтвердите личность, чтобы продолжить.","session_locked"); return; }
        }
        else if(!c.Request.Headers.ContainsKey(Sessions.BackgroundHeader) && now-session.LastActivityAt>TimeSpan.FromSeconds(15))
        {
            // Фоновые запросы (заголовок X-Faiza-Background) не продлевают активность.
            await db.Sessions.Where(x=>x.Id==session.Id&&x.LockedAt==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LastActivityAt,now));
        }

        if(user.MustChangePassword && !c.Request.Path.StartsWithSegments("/api/auth")) { await Deny(c,403,"Сначала смените первоначальный пароль.","password_change_required"); return; }
        if(TwoFactor.SetupRequired(security.Value,user.TotpEnabled,roles) && !c.Request.Path.StartsWithSegments("/api/auth") && !c.Request.Path.StartsWithSegments("/api/time")) { await Deny(c,403,"Для вашей роли обязателен двухфакторный вход. Включите его, чтобы продолжить.","two_factor_setup_required"); return; }
        // Разделение обязанностей: администратор управляет системой, но без явно назначенной финансовой роли
        // не создаёт, не проводит, не согласует и не сторнирует финансовые документы.
        if(c.Request.Method is not ("GET" or "HEAD" or "OPTIONS") && roles.Contains("admin") && !roles.Any(x=>x is "accountant" or "cashier" or "manager")
           && security.Value.SeparateAdminDuties && FinancialPrefixes.Any(x=>c.Request.Path.StartsWithSegments(x,StringComparison.OrdinalIgnoreCase)))
        { await Deny(c,403,"Администратор не выполняет финансовые операции. Назначьте сотруднику роль бухгалтера или кассира.","separation_of_duties"); return; }
        // ERP-роли (кладовщик, торговый представитель, логист, маркетолог) не видят кассу, финансы и администрирование.
        if(ErpRoles.ErpOnly(roles) && !ErpRoles.Allows(c.Request.Path,c.Request.Method)) { await Deny(c,403,"Раздел недоступен для вашей роли.","erp_scope"); return; }
        if(c.User.IsInRole("admin")) { await next(c); return; }
        long? box = long.TryParse(c.Request.Query["cashboxId"],out var b) ? b : null;
        if(c.Request.RouteValues.TryGetValue("id",out var raw) && long.TryParse(raw?.ToString(),out var id))
        {
            if(path.StartsWith("/api/cashboxes/",StringComparison.OrdinalIgnoreCase)) box=id;
            if(path.StartsWith("/api/operations/",StringComparison.OrdinalIgnoreCase)) box=await db.Operations.Where(o=>o.Id==id).Select(o=>(long?)o.CashboxId).SingleOrDefaultAsync();
        }
        if(box.HasValue && !await db.CashAccess.AnyAsync(a=>a.UserId==user.Id&&a.CashboxId==box)) { c.Response.StatusCode=403; return; }
        // Mutation handlers authorize the typed cashbox ID inside their transaction.
        // List endpoints must never leak unassigned cashboxes or operations.
        if(c.Request.Method=="GET" && string.Equals(path,"/api/operations",StringComparison.OrdinalIgnoreCase) && box==null) { await Results.Problem("Выберите доступную кассу.",statusCode:400).ExecuteAsync(c); return; }
        await next(c);
    }
}
