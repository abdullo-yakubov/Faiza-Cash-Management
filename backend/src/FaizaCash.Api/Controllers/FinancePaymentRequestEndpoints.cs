using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Заявки на банковский платёж (V10): автор — бухгалтер или администратор, согласующие — бухгалтер или руководитель
// с доступом к филиалу счёта; проведение — бухгалтер. Правила — в PaymentRequestService.
public static partial class ApiEndpoints
{
    static void MapPaymentRequests(WebApplication app)
    {
        var g = app.MapGroup("/api/finance/payment-requests");

        g.MapGet("", [Authorize(Roles = FinanceReaders)] async (string? status, HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            var accounts = await (await VisibleAccounts(ctx, db, access)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
            var me = ctx.UserId();
            var query = db.PaymentRequests.AsNoTracking().Where(r => accounts.Contains(r.BankAccountId) && (status == null || r.Status == status));
            (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
            var total = await query.CountAsync(ctx.RequestAborted);
            var rows = await query.OrderBy(r => r.Status == "pending_approval" ? 0 : 1).ThenByDescending(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ctx.RequestAborted);
            var approver = ctx.User.IsInRole(Accountant) || ctx.User.IsInRole(Manager);
            return Results.Ok(new { page, pageSize, total, items = rows.Select(r => new { request = PaymentRequestService.View(r), canDecide = approver && r.Status == "pending_approval" && r.CreatedBy != me }) });
        });

        g.MapGet("/{id:long}/history", [Authorize(Roles = FinanceReaders)] async (long id, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var request = await db.PaymentRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ctx.RequestAborted);
            if (request is null) return Results.NotFound();
            await RequireAccount(request.BankAccountId, ctx, db, access);
            var decisions = await db.PaymentRequestDecisions.AsNoTracking().Where(d => d.PaymentRequestId == id).OrderBy(d => d.Id).ToListAsync(ctx.RequestAborted);
            var ids = decisions.Select(d => d.ActorId).Distinct().ToArray();
            var people = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ctx.RequestAborted);
            return Results.Ok(new { request = PaymentRequestService.View(request), decisions = decisions.Select(d => new { d.Id, d.Action, d.ActorId, actor = people.GetValueOrDefault(d.ActorId), d.Reason, d.Amount, timestampUtc = d.CreatedAt }) });
        });

        g.MapPost("", [Authorize(Roles = FinanceWriters)] async (PaymentRequestInput x, HttpContext ctx, CashDb db, ICashboxAccess access, PaymentRequestService requests) =>
        {
            await RequireAccount(x.BankAccountId, ctx, db, access);
            var (request, created) = await requests.Create(x, ctx.UserId(), ctx.RequestAborted);
            return created ? Results.Created($"/api/finance/payment-requests/{request.Id}", PaymentRequestService.View(request)) : Results.Ok(PaymentRequestService.View(request));
        });

        g.MapPut("/{id:long}", [Authorize(Roles = FinanceWriters)] async (long id, int expectedVersion, PaymentRequestInput x, HttpContext ctx, CashDb db, ICashboxAccess access, PaymentRequestService requests) =>
        {
            await RequireAccount(x.BankAccountId, ctx, db, access);
            return Results.Ok(PaymentRequestService.View(await requests.Update(id, expectedVersion, x, ctx.UserId(), ctx.RequestAborted)));
        });

        g.MapPost("/{id:long}/{action:regex(^(submit|approve|reject|cancel|post)$)}", [Authorize(Roles = Admin + "," + Accountant + "," + Manager)]
            async (long id, string action, PaymentRequestActionInput x, HttpContext ctx, CashDb db, ICashboxAccess access, PaymentRequestService requests) =>
        {
            var accountId = await db.PaymentRequests.Where(r => r.Id == id).Select(r => (long?)r.BankAccountId).SingleOrDefaultAsync(ctx.RequestAborted);
            if (accountId is null) return Results.NotFound();
            await RequireAccount(accountId.Value, ctx, db, access);
            var writer = ctx.User.IsInRole(Admin) || ctx.User.IsInRole(Accountant);
            if (action is "submit" or "cancel" or "post" && !writer) return Results.Problem("Действие доступно бухгалтеру.", statusCode: 403);
            var roles = new[] { Admin, Accountant, Manager }.Where(ctx.User.IsInRole).ToArray();
            var (me, ct) = (ctx.UserId(), ctx.RequestAborted);
            var request = action switch
            {
                "submit" => await requests.Submit(id, x.ExpectedVersion, me, ct),
                "approve" => await requests.Decide(id, x.ExpectedVersion, true, x.Reason, me, roles, ct),
                "reject" => await requests.Decide(id, x.ExpectedVersion, false, x.Reason, me, roles, ct),
                "cancel" => await requests.Cancel(id, x.ExpectedVersion, x.Reason, me, ct),
                _ => await requests.Post(id, x.ExpectedVersion, me, ct)
            };
            return Results.Ok(PaymentRequestService.View(request));
        });
    }
}
