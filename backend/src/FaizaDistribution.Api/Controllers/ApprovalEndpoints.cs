using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Maker–checker: автор отправляет документ на согласование, бухгалтер или руководитель с доступом к кассе
// согласует или отклоняет его. Самосогласование запрещено и в коде, и ограничением CK_Operations_Approval.
// Согласование не изменяет остаток: деньги двигает только проведение, которое заново проверяет остаток и лимит.
public static partial class ApiEndpoints
{
    private const string Approvers = Accountant + "," + Manager;

    static void MapApproval(WebApplication app)
    {
        app.MapPost("/api/operations/{id:long}/submit", [Authorize(Roles = Accountant + ",cashier")] async (long id, ApprovalDecisionInput input, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit, IApprovalPolicy policy) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var o = await LockOperation(db, id, ctx.RequestAborted);
            await access.Require(ctx.UserId(), o.CashboxId, ctx.RequestAborted);
            if (o.CreatedBy != ctx.UserId() && !ctx.User.IsInRole(Accountant)) return Results.Problem("Отправить на согласование можно только собственный документ.", statusCode: 403);
            if (o.Version != input.ExpectedVersion) return Results.Problem("Документ изменён другим пользователем. Обновите его.", statusCode: 409);
            // V10: правила могли ужесточить после согласования — такой документ отправляется на согласование заново.
            var levels = Math.Max(o.RequiredApprovals, await policy.RequiredLevels(o, ctx.RequestAborted));
            var resubmit = o.Status == ApprovalRules.Approved && await policy.ValidApprovals(o, ctx.RequestAborted) < levels;
            if (o.Status != ApprovalRules.Draft && !resubmit) return Results.Problem("На согласование отправляется только черновик.", statusCode: 409);
            if (!o.RequiresApproval && levels == 0) return Results.Problem("Документ не требует согласования и проводится сразу.", statusCode: 409);
            (o.RequiresApproval, o.RequiredApprovals) = (true, Math.Max(1, levels));
            (o.Status, o.SubmittedAt, o.ApprovedBy, o.ApprovedAt, o.RejectionReason) = (ApprovalRules.Pending, DateTime.UtcNow, null, null, null);
            o.Version++; o.UpdatedAt = DateTime.UtcNow;
            db.Approvals.Add(new OperationApproval { OperationId = id, Action = "submitted", ActorId = ctx.UserId(), Amount = o.Amount });
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "operation_submitted", "operation", id, new { o.Amount, o.RequiredApprovals }, new AuditScope(CashboxId: o.CashboxId));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(o.View());
        });

        app.MapPost("/api/operations/{id:long}/approve", [Authorize(Roles = Approvers)] async (long id, ApprovalDecisionInput input, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit, IApprovalPolicy policy) =>
            await Decide(id, input, true, ctx, db, access, audit, policy));
        app.MapPost("/api/operations/{id:long}/reject", [Authorize(Roles = Approvers)] async (long id, ApprovalDecisionInput input, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit, IApprovalPolicy policy) =>
            await Decide(id, input, false, ctx, db, access, audit, policy));

        // Центр согласований: согласующему — документы его касс, кассиру — его собственные заявки.
        app.MapGet("/api/approvals", [Authorize(Roles = Approvers + ",cashier," + Auditor)] async (HttpContext ctx, CashDb db, ICashboxAccess access, string? status, long? cashboxId, int page = 1, int pageSize = 25) =>
        {
            if (status is not (null or "pending_approval" or "approved" or "rejected" or "posted" or "all")) return Results.Problem("Некорректный статус.", statusCode: 400);
            var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            if (cashboxId.HasValue) await access.Require(ctx.UserId(), cashboxId.Value, ctx.RequestAborted);
            var approver = ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager) || ctx.User.IsInRole(Auditor);
            var me = ctx.UserId();
            var overdue = DateTime.UtcNow.AddHours(-24);
            var query = db.Operations.AsNoTracking().Include(x => x.Category).Include(x => x.Counterparty).Include(x => x.Author)
                .Where(x => x.RequiresApproval && allowed.Contains(x.CashboxId) && (approver || x.CreatedBy == me) && (!cashboxId.HasValue || x.CashboxId == cashboxId)
                    && (status == "all" || x.Status == (status ?? ApprovalRules.Pending)));
            page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
            var total = await query.CountAsync(ctx.RequestAborted);
            var rows = await query.OrderBy(x => x.SubmittedAt ?? x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { page, pageSize, total, items = rows.Select(x => new { operation = x.View(), canDecide = (ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager)) && x.Status == ApprovalRules.Pending && x.CreatedBy != me,
                overdue = x.Status == ApprovalRules.Pending && x.SubmittedAt < overdue }) });
        });

        // История документа: решения согласования и события журнала по этому документу.
        app.MapGet("/api/operations/{id:long}/history", [Authorize] async (long id, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var o = await db.Operations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ctx.RequestAborted);
            if (o is null) return Results.NotFound();
            await access.Require(ctx.UserId(), o.CashboxId, ctx.RequestAborted);
            var decisions = await db.Approvals.AsNoTracking().Where(x => x.OperationId == id).OrderBy(x => x.Id).ToListAsync(ctx.RequestAborted);
            var events = await db.AuditEvents.AsNoTracking().Where(x => (x.Entity == "operation" || x.Entity == "CashOperation") && x.EntityId == id).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Action, x.UserId, x.Result, x.Reason, timestampUtc = x.CreatedAt }).ToListAsync(ctx.RequestAborted);
            var people = await db.Users.AsNoTracking().Where(u => decisions.Select(d => d.ActorId).Contains(u.Id) || events.Select(e => e.UserId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ctx.RequestAborted);
            return Results.Ok(new
            {
                operation = new { o.Id, o.Status, o.DocumentNumber, o.CreatedAt, o.SubmittedAt, o.ApprovedAt, o.PostedAt, o.RequiresApproval },
                decisions = decisions.Select(d => new { d.Id, d.Action, d.ActorId, actor = people.GetValueOrDefault(d.ActorId), d.Reason, d.Amount, timestampUtc = Sessions.Utc(d.CreatedAt) }),
                events = events.Select(e => new { e.Id, e.Action, e.UserId, user = e.UserId is { } u ? people.GetValueOrDefault(u) : null, e.Result, e.Reason, timestampUtc = Sessions.Utc(e.timestampUtc) })
            });
        });
    }

    private static async Task<CashOperation> LockOperation(CashDb db, long id, CancellationToken ct) =>
        await db.Operations.FromSqlInterpolated($"SELECT * FROM \"Operations\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct) ?? throw new BusinessException("Операция не найдена", 404);

    private static async Task<IResult> Decide(long id, ApprovalDecisionInput input, bool approve, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit, IApprovalPolicy policy)
    {
        var reason = input.Reason?.Trim();
        if (!approve && (string.IsNullOrEmpty(reason) || reason.Length > 500 || reason.Contains('\0'))) return Results.Problem("Укажите причину отклонения (до 500 символов).", statusCode: 400);
        if (reason?.Length > 500 || reason?.Contains('\0') == true) return Results.Problem("Комментарий длиннее 500 символов.", statusCode: 400);
        await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
        var o = await LockOperation(db, id, ctx.RequestAborted);
        await access.Require(ctx.UserId(), o.CashboxId, ctx.RequestAborted);
        if (!ApprovalRules.CanDecide(o.CreatedBy, ctx.UserId()))
        {
            await audit.Add(ctx.UserId(), "approval_self_denied", "operation", id, new { }, new AuditScope(CashboxId: o.CashboxId, Result: "denied"));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Problem("Нельзя согласовать собственный документ.", statusCode: 403, extensions: new Dictionary<string, object?> { ["code"] = "self_approval" });
        }
        if (o.Status != ApprovalRules.Pending) return Results.Problem("Документ не ожидает согласования или решение уже принято.", statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "approval_not_pending" });
        if (o.Version != input.ExpectedVersion) return Results.Problem("Документ изменён. Обновите его перед решением.", statusCode: 409);
        // V10: лимит полномочий согласующего и многоуровневое согласование (каждый уровень — другой сотрудник).
        var action = approve ? "approved" : "rejected";
        if (approve)
        {
            if (!await policy.CanApproveAmount(ctx.UserId(), o.Amount, ctx.RequestAborted))
                return Results.Problem("Сумма превышает ваш лимит согласования.", statusCode: 403, extensions: new Dictionary<string, object?> { ["code"] = "approval_limit" });
            var lastSubmit = await db.Approvals.Where(a => a.OperationId == id && a.Action == "submitted").MaxAsync(a => (long?)a.Id, ctx.RequestAborted) ?? 0;
            if (await db.Approvals.AnyAsync(a => a.OperationId == id && a.Id > lastSubmit && a.ActorId == ctx.UserId() && (a.Action == "approved" || a.Action == "approved_level"), ctx.RequestAborted))
                return Results.Problem("Вы уже согласовали этот документ. Нужен другой согласующий.", statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "approval_duplicate" });
            var required = Math.Max(1, o.RequiredApprovals);
            if (await policy.ValidApprovals(o, ctx.RequestAborted) + 1 >= required) (o.Status, o.ApprovedBy, o.ApprovedAt) = (ApprovalRules.Approved, ctx.UserId(), DateTime.UtcNow);
            else action = "approved_level";
        }
        else (o.Status, o.RejectionReason) = (ApprovalRules.Rejected, reason);
        o.Version++; o.UpdatedAt = DateTime.UtcNow;
        db.Approvals.Add(new OperationApproval { OperationId = id, Action = action, ActorId = ctx.UserId(), Reason = reason, Amount = o.Amount });
        await db.SaveChangesAsync(ctx.RequestAborted);
        await audit.Add(ctx.UserId(), action == "approved_level" ? "operation_approved_level" : approve ? "operation_approved" : "operation_rejected", "operation", id, new { o.Amount, o.RequiredApprovals }, new AuditScope(CashboxId: o.CashboxId, Reason: reason));
        await tx.CommitAsync(ctx.RequestAborted);
        return Results.Ok(o.View());
    }
}
