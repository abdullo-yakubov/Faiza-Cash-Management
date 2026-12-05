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
    const string IntegrationVersion = "1.0";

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
            endpoints = new[] { "POST /counterparties", "POST /settlements", "GET /payments?since=&from=&limit=", "GET /exchanges" }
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

        // Выгрузка проведённых денежных документов для внешней системы: курсор по возрастанию Id, безопасный повтор запроса.
        g.MapGet("/payments", [Authorize(Roles = FinanceWriters + "," + Auditor)] async (long? since, DateOnly? from, int? limit, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var take = Math.Clamp(limit ?? 200, 1, 1000);
            var rows = await db.Operations.AsNoTracking().Where(o => o.Status == "posted" && o.Id > (since ?? 0) && (from == null || o.Date >= from) && boxes.Contains(o.CashboxId)).OrderBy(o => o.Id).Take(take)
                .Select(o => new { o.Id, o.DocumentNumber, o.Date, o.Type, o.Amount, o.CashboxId, o.CounterpartyId, o.CategoryId, o.IsReversal, o.ReversalOfId, o.TransferId, o.PostedAt }).ToListAsync(ctx.RequestAborted);
            return Results.Ok(new { version = IntegrationVersion, items = rows, next = rows.Count == take ? rows[^1].Id : (long?)null });
        });

        g.MapGet("/exchanges", [Authorize(Roles = FinanceWriters + "," + Auditor)] async (string? system, CashDb db, HttpContext ctx, int page = 1, int pageSize = 50) =>
            await Paged(db.IntegrationExchanges.AsNoTracking().Where(e => system == null || e.System == system).OrderByDescending(e => e.Id), page, pageSize,
                e => new { e.Id, e.System, e.EntityType, e.ExternalId, e.EntityId, e.Status, e.Error, e.Attempts, e.CreatedAt, e.UpdatedAt }));
    }
}
