using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Интеграционный API v1 (1С и другие системы). Аутентификация — тот же JWT служебной учётной записи с ролью бухгалтера
// (или администратора для справочников). Идемпотентность — по (system, entityType, externalId): повтор с теми же данными
// возвращает тот же объект, с другими — 409 integration_conflict; каждая попытка фиксируется в журнале обмена.
public static partial class ApiEndpoints
{
    const string IntegrationVersion = "1.1";

    static string PayloadHash(object payload) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))));

    static (string System, string ExternalId) IntegrationKey(string? system, string? externalId)
    {
        var s = system?.Trim().ToLowerInvariant();
        var e = externalId?.Trim();
        if (s is null || !Regex.IsMatch(s, "^[a-z0-9_-]{1,30}$")) throw new BusinessException("Код системы — латиница, цифры, «-», «_» (до 30 символов).", 400);
        if (string.IsNullOrEmpty(e) || e.Length > 100 || e.Contains('\0')) throw new BusinessException("Внешний идентификатор — от 1 до 100 символов.", 400);
        return (s, e);
    }

    /// <summary>Повтор или конфликт по уже записанному внешнему идентификатору; null — объекта ещё нет.</summary>
    static async Task<IResult?> Replay(CashDb db, Audit audit, Guid actor, string system, string type, string externalId, string hash, CancellationToken ct)
    {
        var row = await db.IntegrationExchanges.SingleOrDefaultAsync(x => x.System == system && x.EntityType == type && x.ExternalId == externalId, ct);
        if (row is null) return null;
        row.Attempts++; row.UpdatedAt = DateTime.UtcNow;
        var conflict = row.PayloadHash != hash;
        row.Error = conflict ? "Повтор с другими данными отклонён." : row.Error;
        await db.SaveChangesAsync(ct);
        await audit.Add(actor, conflict ? "integration_conflict" : "integration_replayed", "integration_exchange", row.Id, new { system, type, externalId });
        return conflict
            ? Results.Problem("Внешний идентификатор уже связан с объектом с другими данными.", statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "integration_conflict", ["entityId"] = row.EntityId })
            : Results.Ok(new { exchangeId = row.Id, entityType = type, entityId = row.EntityId, externalId, replayed = true });
    }

    static void MapIntegration(WebApplication app)
    {
        var g = app.MapGroup("/api/integration/v1").RequireRateLimiting(RateLimitPolicies.Integration);

        g.MapGet("/contract", [Authorize(Roles = FinanceWriters + "," + Auditor)] () => Results.Ok(new
        {
            version = IntegrationVersion,
            authentication = "Bearer JWT служебной учётной записи (роль accountant; справочники — admin или accountant), обязательная 2FA при выдаче токена",
            idempotency = "(system, entityType, externalId): повтор с теми же данными — 200 и тот же entityId; с другими — 409 integration_conflict",
            money = "Суммы — строки с двумя знаками (\"100.10\"), валюта организации TJS, даты — yyyy-MM-dd по Asia/Dushanbe",
            cursor = "GET /events?after=<cursor>: сохраняйте значение cursor из ответа и передавайте его в следующем запросе; события упорядочены по Sequence публикации, сторно — отдельное событие payment.reversed",
            deprecated = new[] { "GET /payments (курсор по Id документа может пропустить поздно проведённый черновик; используйте /events)" },
            endpoints = new[] { "POST /counterparties", "POST /settlements", "GET /events?after=&limit=", "GET /payments?since=&from=&limit=", "GET /exchanges" }
        }));

        g.MapPost("/counterparties", [Authorize(Roles = FinanceWriters)] async (IntegrationCounterpartyInput x, HttpContext ctx, CashDb db, Audit audit) =>
        {
            var (system, externalId) = IntegrationKey(x.System, x.ExternalId);
            var name = FinanceLedger.Text(x.Name, 200, "Укажите наименование контрагента (до 200 символов).");
            var kind = x.Kind?.Trim().ToLowerInvariant() ?? "other";
            if (kind is not ("client" or "supplier" or "employee" or "other")) return Results.Problem("Тип контрагента: client, supplier, employee или other.", statusCode: 400);
            var tax = string.IsNullOrWhiteSpace(x.TaxCode) ? null : FinanceLedger.Text(x.TaxCode, 20, "ИНН — до 20 символов.");
            var hash = PayloadHash(new { name, kind, tax });
            var me = ctx.UserId();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            if (await Replay(db, audit, me, system, "counterparty", externalId, hash, ctx.RequestAborted) is { } replay) { await tx.CommitAsync(ctx.RequestAborted); return replay; }
            var party = new Counterparty { Name = name, Kind = kind, TaxCode = tax };
            db.Counterparties.Add(party);
            await db.SaveChangesAsync(ctx.RequestAborted);
            var row = new IntegrationExchange { System = system, EntityType = "counterparty", ExternalId = externalId, EntityId = party.Id, PayloadHash = hash, CreatedBy = me };
            db.IntegrationExchanges.Add(row);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(me, "integration_applied", "integration_exchange", row.Id, new { system, type = "counterparty", externalId, party.Id });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Created($"/api/integration/v1/exchanges/{row.Id}", new { exchangeId = row.Id, entityType = "counterparty", entityId = party.Id, externalId, replayed = false });
        });

        g.MapPost("/settlements", [Authorize(Roles = FinanceWriters)] async (IntegrationSettlementInput x, HttpContext ctx, CashDb db, Audit audit, ISettlementService settlements, ICashboxAccess access) =>
        {
            var (system, externalId) = IntegrationKey(x.System, x.ExternalId);
            var direction = x.Direction?.Trim().ToLowerInvariant();
            if (direction is not ("receivable" or "payable") || !Money.IsValid(x.TotalAmount)) return Results.Problem("Проверьте направление и сумму задолженности.", statusCode: 400);
            var reference = FinanceLedger.Text(x.BasisReference, 120, "Укажите номер документа-основания (до 120 символов).");
            var (_, partyExternal) = IntegrationKey(system, x.CounterpartyExternalId);
            if (x.BranchId.HasValue || await BranchScope.Allowed(ctx, db, access) is not null) await RequireBranch(x.BranchId, ctx, db, access);
            var hash = PayloadHash(new { direction, partyExternal, reference, x.TotalAmount, x.DueDate, x.BranchId });
            var me = ctx.UserId();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            if (await Replay(db, audit, me, system, "settlement", externalId, hash, ctx.RequestAborted) is { } replay) { await tx.CommitAsync(ctx.RequestAborted); return replay; }
            var partyId = await db.IntegrationExchanges.Where(e => e.System == system && e.EntityType == "counterparty" && e.ExternalId == partyExternal).Select(e => e.EntityId).SingleOrDefaultAsync(ctx.RequestAborted);
            if (partyId is null) return Results.Problem("Контрагент с таким внешним идентификатором ещё не передан.", statusCode: 422, extensions: new Dictionary<string, object?> { ["code"] = "integration_missing_counterparty" });
            var row = new IntegrationExchange { System = system, EntityType = "settlement", ExternalId = externalId, PayloadHash = hash, CreatedBy = me };
            db.IntegrationExchanges.Add(row);
            await db.SaveChangesAsync(ctx.RequestAborted);
            var source = new SettlementSource("integration-" + system, "external", row.Id, reference, partyId.Value, x.BranchId, x.TotalAmount, x.DueDate, me);
            row.EntityId = direction == "receivable" ? await settlements.CreateReceivable(source, ctx.RequestAborted) : await settlements.CreatePayable(source, ctx.RequestAborted);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(me, "integration_applied", "integration_exchange", row.Id, new { system, type = "settlement", externalId, row.EntityId });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Created($"/api/integration/v1/exchanges/{row.Id}", new { exchangeId = row.Id, entityType = "settlement", entityId = row.EntityId, externalId, replayed = false });
        });

        // Устаревшая выгрузка (v1.0): курсор по Id документа. Черновик с меньшим Id, проведённый позже, сюда не попадёт —
        // поведение сохранено для совместимости старых клиентов, новые клиенты используют GET /events (заголовки Deprecation/Link).
        g.MapGet("/payments", [Authorize(Roles = FinanceWriters + "," + Auditor)] async (long? since, DateOnly? from, int? limit, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var take = Math.Clamp(limit ?? 200, 1, 1000);
            var rows = await db.Operations.AsNoTracking().Where(o => o.Status == "posted" && o.Id > (since ?? 0) && (from == null || o.Date >= from) && boxes.Contains(o.CashboxId)).OrderBy(o => o.Id).Take(take)
                .Select(o => new { o.Id, o.DocumentNumber, o.Date, o.Type, o.Amount, o.CashboxId, o.CounterpartyId, o.CategoryId, o.IsReversal, o.ReversalOfId, o.TransferId, o.PostedAt }).ToListAsync(ctx.RequestAborted);
            ctx.Response.Headers["Deprecation"] = "true";
            ctx.Response.Headers.Link = "</api/integration/v1/events>; rel=\"successor-version\"";
            return Results.Ok(new { version = IntegrationVersion, items = rows, next = rows.Count == take ? rows[^1].Id : (long?)null });
        });

        // D-102: журнал событий проведения (transactional outbox). Курсор — глобальный Sequence публикации: документ,
        // проведённый позже, получает больший номер независимо от своего Id, поэтому клиент ничего не пропускает.
        // Повторный запрос с тем же after безопасен; сторно — отдельное событие payment.reversed.
        g.MapGet("/events", [Authorize(Roles = FinanceWriters + "," + Auditor)] async (long? after, int? limit, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            if (after is < 0) return Results.Problem("Курсор after не может быть отрицательным.", statusCode: 400);
            var ct = ctx.RequestAborted;
            await IntegrationOutbox.PublishPending(db, ct);
            var boxes = await access.AllowedCashboxes(ctx.UserId(), ct);
            var take = Math.Clamp(limit ?? 200, 1, 1000);
            var cursor = after ?? 0;
            // Окно просмотра считается по всем опубликованным событиям, а фильтр касс применяется после:
            // курсор продвигается и через чужие события, не раскрывая их содержимого.
            var window = await db.IntegrationEvents.AsNoTracking().Where(e => e.Sequence > cursor).OrderBy(e => e.Sequence).Take(take)
                .Select(e => new { Sequence = e.Sequence!.Value, e.CashboxId }).ToListAsync(ct);
            var last = window.Count > 0 ? window[^1].Sequence : cursor;
            var items = await db.IntegrationEvents.AsNoTracking().Where(e => e.Sequence > cursor && e.Sequence <= last && boxes.Contains(e.CashboxId))
                .OrderBy(e => e.Sequence)
                .Join(db.Operations, e => e.OperationId, o => o.Id, (e, o) => new
                {
                    e.EventId, sequence = e.Sequence, e.Version, e.Type, e.CreatedAt, e.PublishedAt,
                    payment = new { o.Id, o.DocumentNumber, o.Date, o.Type, o.Amount, o.CashboxId, o.CounterpartyId, o.CategoryId, o.IsReversal, o.ReversalOfId, o.TransferId, o.PostedAt },
                }).ToListAsync(ct);
            return Results.Ok(new { version = IntegrationVersion, items, cursor = last, hasMore = window.Count == take });
        });

        // D-103: журнал обмена ограничен областью доступа. Контрагенты — глобальный справочник (D-018), задолженности —
        // только видимых филиалов (и общие для организации); записи других типов видит лишь администратор.
        g.MapGet("/exchanges", [Authorize(Roles = FinanceWriters + "," + Auditor)] async (string? system, CashDb db, HttpContext ctx, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            var branches = await BranchScope.Allowed(ctx, db, access);
            var query = db.IntegrationExchanges.AsNoTracking().Where(e => system == null || e.System == system);
            if (branches is not null)
            {
                var settlements = db.Settlements.Visible(branches).Select(s => (long?)s.Id);
                query = query.Where(e => e.EntityType == "counterparty" || e.EntityType == "settlement" && settlements.Contains(e.EntityId));
            }
            return await Paged(query.OrderByDescending(e => e.Id), page, pageSize,
                e => new { e.Id, e.System, e.EntityType, e.ExternalId, e.EntityId, e.Status, e.Error, e.Attempts, e.CreatedAt, e.UpdatedAt });
        });
    }
}
