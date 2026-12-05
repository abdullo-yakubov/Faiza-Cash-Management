using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// CRM V10 (M06): журнал взаимодействий с партнёрами и очередь следующих шагов.
public static partial class DistributionApi
{
    internal static readonly string[] InteractionChannels = ["call", "visit", "meeting", "email", "message"];

    static object InteractionView(PartnerInteraction x) => new
    {
        x.Id, x.CounterpartyId, x.Date, x.Channel, x.Subject, x.Result, x.NextActionDate, x.NextAction, x.NextActionDoneAt, x.CreatedBy, x.CreatedAt,
    };

    static void MapPartnerInteractions(RouteGroupBuilder api)
    {

        api.MapGet("/partners/{counterpartyId:long}/interactions", async (long counterpartyId, CashDb db, CancellationToken ct) =>
        {
            if (!await db.Counterparties.AnyAsync(c => c.Id == counterpartyId, ct)) return Results.NotFound();
            var rows = await db.PartnerInteractions.AsNoTracking().Where(x => x.CounterpartyId == counterpartyId)
                .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Take(500).ToListAsync(ct);
            return Results.Ok(rows.Select(InteractionView));
        }).RequireAuthorization(p => p.RequireRole(PartnerReaders.Split(',')));

        api.MapGet("/interactions/next-actions", async (DateOnly? until, CashDb db, CancellationToken ct) =>
        {
            var limit = until ?? Local.Today.AddDays(7);
            var rows = await db.PartnerInteractions.AsNoTracking()
                .Where(x => x.NextActionDate != null && x.NextActionDoneAt == null && x.NextActionDate <= limit)
                .OrderBy(x => x.NextActionDate).ThenBy(x => x.Id).Take(500)
                .Select(x => new { interaction = x, partner = x.Counterparty.Name }).ToListAsync(ct);
            var today = Local.Today;
            return Results.Ok(rows.Select(r => new { item = InteractionView(r.interaction), r.partner, overdue = r.interaction.NextActionDate < today }));
        }).RequireAuthorization(p => p.RequireRole(PartnerReaders.Split(',')));

        api.MapPost("/partners/{counterpartyId:long}/interactions", async (long counterpartyId, PartnerInteractionInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            var actor = ctx.UserId();
            var channel = x.Channel?.Trim().ToLowerInvariant() ?? "";
            if (!InteractionChannels.Contains(channel)) throw new BusinessException("Канал: call, visit, meeting, email или message.", 400);
            var subject = Name(x.Subject, 200);
            var result = Optional(x.Result, 1000);
            var nextAction = Optional(x.NextAction, 300);
            if (x.RequestKey == Guid.Empty || x.Date == DateOnly.MinValue || x.Date > Local.Today)
                throw new BusinessException("Проверьте дату взаимодействия и ключ запроса.", 400);
            if ((x.NextActionDate is null) != (nextAction is null) || x.NextActionDate is { } next && next < x.Date)
                throw new BusinessException("Следующий шаг: укажите действие и дату не раньше даты взаимодействия.", 400);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, $"crm-interaction-create:{actor}:{x.RequestKey}", ct);
            var saved = await db.PartnerInteractions.AsNoTracking().SingleOrDefaultAsync(i => i.CreatedBy == actor && i.RequestKey == x.RequestKey, ct);
            if (saved is not null)
                return saved.CounterpartyId == counterpartyId && saved.Date == x.Date && saved.Channel == channel && saved.Subject == subject && saved.Result == result && saved.NextActionDate == x.NextActionDate && saved.NextAction == nextAction
                    ? Results.Ok(InteractionView(saved)) : throw new BusinessException("Ключ уже использован для другого запроса.", 409);
            if (!await db.Counterparties.AnyAsync(c => c.Id == counterpartyId && c.Active, ct)) throw new BusinessException("Партнёр не найден.", 404);
            var row = new PartnerInteraction
            {
                CounterpartyId = counterpartyId, Date = x.Date, Channel = channel, Subject = subject, Result = result,
                NextActionDate = x.NextActionDate, NextAction = nextAction, RequestKey = x.RequestKey, CreatedBy = actor,
            };
            db.PartnerInteractions.Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Add(actor, "crm_interaction_created", "partner_interaction", row.Id, new { row.CounterpartyId, row.Channel, row.Date, row.NextActionDate });
            await tx.CommitAsync(ct);
            return Results.Created($"/api/distribution/partners/{counterpartyId}/interactions", InteractionView(row));
        }).RequireAuthorization(p => p.RequireRole(CrmWriters.Split(',')));

        api.MapPost("/interactions/{id:long}/done", async (long id, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var ct = ctx.RequestAborted;
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await Lock(db, "crm-interaction:" + id, ct);
            var row = await db.PartnerInteractions.SingleOrDefaultAsync(i => i.Id == id, ct);
            if (row is null) return Results.NotFound();
            if (row.NextActionDate is null) throw new BusinessException("У записи нет следующего шага.", 400);
            if (row.NextActionDoneAt is null)
            {
                // Точность PostgreSQL — микросекунды: ответ совпадает с тем, что потом вернёт база.
                var now = DateTime.UtcNow;
                row.NextActionDoneAt = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
                await db.SaveChangesAsync(ct);
                await audit.Add(ctx.UserId(), "crm_next_action_done", "partner_interaction", row.Id, new { row.CounterpartyId, row.NextActionDate });
            }
            await tx.CommitAsync(ct);
            return Results.Ok(InteractionView(row));
        }).RequireAuthorization(p => p.RequireRole(CrmWriters.Split(',')));
    }
}
