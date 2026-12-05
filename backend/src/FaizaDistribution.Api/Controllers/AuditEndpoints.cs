using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
namespace FaizaDistribution.Api;

public static class AuditEndpoints
{
    private static readonly Dictionary<string,string> Actions=new()
    {
        ["login"]="Вход в систему",["login_failed"]="Неудачная попытка входа",["logout"]="Выход из системы",
        ["password_changed"]="Изменён пароль",["user_created"]="Создан пользователь",["user_updated"]="Изменён пользователь",
        ["cashbox_created"]="Создана касса",["cash_access_granted"]="Выдан доступ к кассе",["cash_access_revoked"]="Отозван доступ к кассе",["operation_created"]="Создан черновик",["operation_updated"]="Изменён черновик",
        ["operation_deleted"]="Удалён черновик",["operation_posted"]="Проведён кассовый документ",["reversal_created"]="Создано сторно",
        ["user_password_reset"]="Сброшен пароль сотрудника",["password_recovered"]="Пароль восстановлен по почте",
        ["two_factor_enabled"]="Включён двухфакторный вход",["two_factor_disabled"]="Отключён двухфакторный вход",["two_factor_reset"]="Сброшен двухфакторный вход сотрудника",["two_factor_failed"]="Неверный код двухфакторного входа",
        ["shift_opened"]="Открыта смена",["shift_closed"]="Закрыта смена",["cashbox_updated"]="Изменена касса",["cashbox_opening_set"]="Установлен начальный остаток",["settings_updated"]="Изменены настройки организации",
        ["settlement_cancelled"]="Отменена задолженность",["settlement_responsible_changed"]="Изменён ответственный за задолженность",["representative_receipt_cancelled"]="Отменена расписка представителя",["backup_created"]="Создана резервная копия",["backup_verified"]="Проверена резервная копия",
        ["backup_restore_tested"]="Проверено восстановление копии",["automation_job_started"]="Запущена фоновая задача",["branch_created"]="Создан филиал",["branch_updated"]="Изменён филиал",["cash_transfer_posted"]="Проведён межкассовый перевод",
        ["settlement_created"]="Создана задолженность",["settlement_payment_allocated"]="Погашена задолженность",["settlement_payment_released"]="Погашение отменено сторно",
        ["representative_receipt_created"]="Зарегистрировано получение денег",["representative_receipt_handed_over"]="Деньги переданы кассиру",["representative_receipt_accepted"]="Деньги приняты в кассу",
        ["report_exported"]="Выгружен отчёт CSV",["pdf_exported"]="Выгружен отчёт PDF",
        ["login_blocked"]="Вход временно заблокирован",["login_new_device"]="Вход с нового устройства",["refresh_token_reuse"]="Повторное использование токена сеанса",
        ["session_locked"]="Рабочее место заблокировано",["session_unlocked"]="Рабочее место разблокировано",["session_unlock_failed"]="Неудачная разблокировка",["session_revoked"]="Сеанс завершён",
        ["user_sessions_revoked"]="Завершены сеансы сотрудника",["password_change_failed"]="Неудачная смена пароля",["user_password_reset_link"]="Выдана ссылка сброса пароля",["user_password_reset_denied"]="Отказано в сбросе пароля",
        ["two_factor_setup_started"]="Начато подключение двухфакторного входа",["two_factor_recovery_codes_regenerated"]="Перевыпущены резервные коды",["two_factor_reset_denied"]="Отказано в сбросе двухфакторного входа",
        ["operation_submitted"]="Документ отправлен на согласование",["operation_approved"]="Документ согласован",["operation_rejected"]="Документ отклонён",["approval_self_denied"]="Попытка самосогласования",
        ["shift_difference_reviewed"]="Рассмотрено расхождение смены",["cashbox_archived"]="Касса переведена в архив",["security_settings_updated"]="Изменены настройки безопасности",
        ["access_denied"]="Отказ в доступе",["audit_integrity_checked"]="Проверена целостность журнала",["audit_exported"]="Выгружен журнал аудита",
        ["data_added"]="Добавлена запись",["data_modified"]="Изменена запись",["data_deleted"]="Удалена запись"
    };
    private static readonly Dictionary<string,string> Entities=new()
    {
        ["user"]="Пользователь",["User"]="Пользователь",["UserRole"]="Роль пользователя",["Role"]="Роль",
        ["cashbox"]="Касса",["Cashbox"]="Касса",["operation"]="Кассовый документ",["CashOperation"]="Кассовый документ",
        ["report"]="Отчёт",["shift_report"]="Отчёт по сменам",["branch_report"]="Отчёт по филиалу",["transfer_report"]="Отчёт по переводам",["settlement_report"]="Отчёт по задолженностям",["shift"]="Кассовая смена",["organization"]="Организация",["backup"]="Резервная копия",["branch"]="Филиал",["Branch"]="Филиал",["cash_transfer"]="Перевод",["CashTransfer"]="Перевод",["settlement"]="Задолженность",["Settlement"]="Задолженность",["PaymentAllocation"]="Погашение долга",["representative_receipt"]="Расписка представителя",["RepresentativeReceipt"]="Расписка представителя",["Category"]="Категория",["Counterparty"]="Контрагент",["Organization"]="Организация",
        ["DocumentSequence"]="Нумерация документов",["CashAccess"]="Доступ к кассе",["Currency"]="Валюта",["DocumentType"]="Вид документа",["CashShift"]="Кассовый день",["CashboxOpening"]="Начальный остаток",["audit"]="Журнал аудита",["request"]="Запрос к системе",["OperationApproval"]="Согласование"
    };
    // Модули V10 добавляют свои названия событий и сущностей, не меняя словари выше.
    static AuditEndpoints(){foreach(var (k,v) in DistributionApi.AuditActions.Concat(ApiEndpoints.FinanceAuditActions).Concat(ApiEndpoints.ProfileAuditActions))Actions.TryAdd(k,v);foreach(var (k,v) in DistributionApi.AuditEntities.Concat(ApiEndpoints.FinanceAuditEntities))Entities.TryAdd(k,v);}
    public static void MapAudit(this WebApplication app)
    {
        var group=app.MapGroup("/api/audit").RequireAuthorization(p=>p.RequireRole("admin","accountant","manager","auditor"));
        group.MapGet("/options",async(CashDb db)=>Results.Ok(new {
            users=await db.Users.OrderBy(u=>u.FullName).Select(u=>new {u.Id,u.FullName}).ToListAsync(),
            actions=Actions.Select(x=>new{code=x.Key,name=x.Value}),entities=Entities.Select(x=>new{code=x.Key,name=x.Value})
        }));
        group.MapGet("",async(CashDb db,HttpContext ctx,ICashboxAccess access,string? from,string? to,Guid? userId,string? entity,string? action,bool? includeTechnical,long? cashboxId,long? branchId,string? result,long? entityId,int page=1,int pageSize=50)=>
        {
            var start=Moment(from,false);var end=Moment(to,true);
            var rows=(await Visible(db,ctx,access)).AsNoTracking().Where(x=>(!start.HasValue||x.CreatedAt>=start)&&(!end.HasValue||x.CreatedAt<=end)&&(!userId.HasValue||x.UserId==userId)&&(entity==null||x.Entity==entity)&&(action==null||x.Action==action)
                &&(!cashboxId.HasValue||x.CashboxId==cashboxId)&&(!branchId.HasValue||x.BranchId==branchId)&&(result==null||x.Result==result)&&(!entityId.HasValue||x.EntityId==entityId));
            // No events are removed. Technical grouping is an explicit optional filter.
            if(includeTechnical==false)rows=rows.Where(x=>!x.Action.StartsWith("data_") || !(new[]{"CashOperation","DocumentSequence","UserRole","Role","Currency"}).Contains(x.Entity));
            page=Math.Max(1,page);pageSize=Math.Clamp(pageSize,1,100);
            var total=await rows.CountAsync();
            var events=await rows.OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Skip((page-1)*pageSize).Take(pageSize).ToListAsync();
            var users=await db.Users.Where(u=>events.Select(e=>e.UserId).Contains(u.Id)).ToDictionaryAsync(u=>u.Id,u=>u.FullName);
            var operationIds=events.Where(x=>x.Entity=="operation"&&x.EntityId.HasValue).Select(x=>x.EntityId!.Value).ToArray();
            var operations=await db.Operations.Where(x=>operationIds.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>new{x.DocumentNumber,x.Type,x.Description});
            return Results.Ok(new {page,pageSize,total,items=events.Select(e=>{
                var actionName=Actions.GetValueOrDefault(e.Action,"Действие пользователя");
                var entityName=Entities.GetValueOrDefault(e.Entity,"Запись системы");
                var userName=e.UserId.HasValue?users.GetValueOrDefault(e.UserId.Value,"Удалённый пользователь"):"Система";
                var description=entityName;
                if(e.Entity=="operation"&&e.EntityId.HasValue&&operations.TryGetValue(e.EntityId.Value,out var op))description=$"{Texts.T(op.Type=="income"?"Приход":"Расход")} · {op.DocumentNumber??Texts.T("Черновик №{0}",e.EntityId)} · {op.Description}";
                var details=SafeDetails(e.Details);
                // Адрес и браузер видят только администратор и аудитор.
                var investigator=ctx.User.IsInRole("admin")||ctx.User.IsInRole("auditor");
                return new {e.Id,eventId=e.Id,e.UserId,e.Action,e.Entity,e.EntityId,e.CreatedAt,timestampUtc=e.CreatedAt,details,userName,actionName,entityName,description,isTechnical=e.Action.StartsWith("data_"),
                    e.UserRole,e.BranchId,e.CashboxId,e.ShiftId,e.Reason,e.Result,e.SessionId,e.CorrelationId,ipAddress=investigator?e.IpAddress:null,userAgent=investigator?e.UserAgent:null};
            })});
        });
    }
    /// <summary>Дата без времени — это день Душанбе, для «по» берётся его конец. Иначе ожидается момент со смещением.</summary>
    private static DateTime? Moment(string? value,bool endOfDay)
    {
        if(string.IsNullOrWhiteSpace(value))return null;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        if(DateOnly.TryParseExact(value,"yyyy-MM-dd",culture,System.Globalization.DateTimeStyles.None,out var day)&&day.Year is >1900 and <9000)
        {
            var utc=TimeZoneInfo.ConvertTimeToUtc((endOfDay?day.AddDays(1):day).ToDateTime(TimeOnly.MinValue),TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe"));
            return endOfDay?utc.AddTicks(-10):utc;
        }
        return DateTimeOffset.TryParse(value,culture,System.Globalization.DateTimeStyles.AssumeUniversal,out var moment)?moment.UtcDateTime:throw new BusinessException("Некорректная дата журнала.",400);
    }

    /// <summary>Администратор видит весь журнал, остальные — свои действия, справочники и события назначенных касс.</summary>
    private static async Task<IQueryable<AuditEvent>> Visible(CashDb db,HttpContext ctx,ICashboxAccess access)
    {
        if(ctx.User.IsInRole("admin"))return db.AuditEvents;
        var user=ctx.UserId();
        var boxes=await access.AllowedCashboxes(user,ctx.RequestAborted);
        var debts=db.Settlements.Visible(await BranchScope.Allowed(ctx,db,access)).Select(x=>x.Id);
        return db.AuditEvents.Where(x=>x.UserId==user
            ||x.Entity=="Category"||x.Entity=="Counterparty"||x.Entity=="DocumentType"
            ||x.EntityId!=null&&(
                (x.Entity=="cashbox"||x.Entity=="Cashbox"||x.Entity=="CashAccess")&&boxes.Contains(x.EntityId.Value)
                ||(x.Entity=="operation"||x.Entity=="CashOperation")&&db.Operations.Any(o=>o.Id==x.EntityId&&boxes.Contains(o.CashboxId))
                ||(x.Entity=="shift"||x.Entity=="CashShift")&&db.Shifts.Any(s=>s.Id==x.EntityId&&boxes.Contains(s.CashboxId))
                ||(x.Entity=="cash_transfer"||x.Entity=="CashTransfer")&&db.Transfers.Any(t=>t.Id==x.EntityId&&boxes.Contains(t.SourceCashboxId)&&boxes.Contains(t.TargetCashboxId))
                ||(x.Entity=="representative_receipt"||x.Entity=="RepresentativeReceipt")&&db.RepresentativeReceipts.Any(r=>r.Id==x.EntityId&&boxes.Contains(r.CashboxId))
                ||(x.Entity=="settlement"||x.Entity=="Settlement")&&debts.Contains(x.EntityId.Value)));
    }
    private static string SafeDetails(string raw)
    {
        try {
            using var document=JsonDocument.Parse(raw);
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return "{}";
            var safe=document.RootElement.EnumerateObject().Where(p=>!new[]{"password","oldPassword","newPassword","passwordHash","token","accessToken","refreshToken","hash","ip"}.Contains(p.Name,StringComparer.OrdinalIgnoreCase)).ToDictionary(p=>p.Name,p=>p.Value.Clone());
            return JsonSerializer.Serialize(safe);
        } catch(JsonException){return "{}";}
    }
}
