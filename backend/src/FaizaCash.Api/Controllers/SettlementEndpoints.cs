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
private const string DebtReaders = Admin + "," + Accountant + "," + Manager + "," + Auditor, DebtWriters = Admin + "," + Accountant + "," + Manager;

internal static System.Linq.Expressions.Expression<Func<Settlement, object>> SettlementRow(DateOnly date) => x => new
{
    x.Id, x.CounterpartyId, counterparty = x.CounterpartyNameSnapshot ?? x.Counterparty.Name, x.Direction, x.BasisType, x.BasisReference, x.TotalAmount, x.PaidAmount,
    remaining = x.TotalAmount - x.PaidAmount, x.Status, x.DueDate, overdue = (x.Status == "open" || x.Status == "partially_paid") && x.DueDate < date,
    x.BranchId, branch = x.Branch == null ? null : x.Branch.Name, x.ResponsibleId, responsible = x.Responsible == null ? null : x.Responsible.FullName, x.CancelReason
};
static object SettlementView(Settlement x) => new { x.Id, x.CounterpartyId, x.Direction, x.BasisType, x.BasisReference, x.TotalAmount, x.PaidAmount, remaining = x.TotalAmount - x.PaidAmount, x.Status, x.DueDate, x.BranchId, x.ResponsibleId };
static string CancelReason(CancelInput x) => x.Reason?.Trim() is { Length: >= 3 and <= 500 } reason && !reason.Contains('\0') ? reason : throw new BusinessException("Укажите причину отмены (от 3 до 500 символов).", 400);
static async Task<Settlement?> LockSettlement(CashDb db, long id, HttpContext ctx, ICashboxAccess access)
{
    var branches = await BranchScope.Allowed(ctx, db, access);
    var row = await db.Settlements.FromSqlInterpolated($"SELECT * FROM \"Settlements\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ctx.RequestAborted);
    return row is null || branches is not null && row.BranchId is { } branch && !branches.Contains(branch) ? null : row;
}

static void MapSettlement(WebApplication app, IConfiguration configuration)
{
app.MapGet("/api/settlements", [Authorize(Roles = DebtReaders)] async ([AsParameters] SettlementFilter f, HttpContext ctx, CashDb db, ICashboxAccess access) =>
{
    var date = f.Date();
    return Results.Ok(await f.Apply(db.Settlements, await BranchScope.Allowed(ctx, db, access))
        .OrderBy(x => x.DueDate).ThenByDescending(x => x.CreatedAt).Take(500).Select(SettlementRow(date)).ToListAsync(ctx.RequestAborted));
});
app.MapPost("/api/settlements", [Authorize(Roles = DebtWriters)] async (SettlementInput x, CashDb db, Audit audit, HttpContext ctx, ICashboxAccess access) =>
{
    var ct = ctx.RequestAborted;
    var direction = x.Direction?.Trim().ToLowerInvariant();
    var basis = x.BasisType?.Trim().ToLowerInvariant();
    var reference = x.BasisReference?.Trim();
    if (direction is not ("receivable" or "payable") || basis is not ("order" or "delivery" or "return" or "manual") || string.IsNullOrEmpty(reference) || reference.Length > 120 || reference.Contains('\0')
        || !Money.IsValid(x.TotalAmount) || x.DueDate < Local.Today.AddYears(-20) || x.DueDate > Local.Today.AddYears(50) || x.RequestKey == Guid.Empty)
        return Results.Problem("Проверьте направление, основание, сумму и срок задолженности.", statusCode: 400);
    var branches = await BranchScope.Allowed(ctx, db, access);
    var branchId = x.BranchId ?? (branches is { Length: 1 } ? branches[0] : null);
    if (branches is not null && branchId is null) return Results.Problem("Выберите филиал задолженности.", statusCode: 400);
    if (branches is not null && !branches.Contains(branchId!.Value)) return Results.Problem("Нет доступа к филиалу.", statusCode: 403);
    var actor = ctx.UserId();
    if (x.RequestKey is { } key && await db.Settlements.AsNoTracking().SingleOrDefaultAsync(s => s.CreatedBy == actor && s.RequestKey == key, ct) is { } saved)
        return saved.CounterpartyId == x.CounterpartyId && saved.Direction == direction && saved.BasisType == basis && saved.BasisReference == reference
            && saved.TotalAmount == x.TotalAmount && saved.DueDate == x.DueDate && saved.BranchId == branchId
            ? Results.Ok(SettlementView(saved))
            : Results.Problem("Ключ уже использован для другого запроса.", statusCode: 409);
    var party = await db.Counterparties.AsNoTracking().SingleOrDefaultAsync(c => c.Id == x.CounterpartyId && c.Active, ct);
    if (party is null) return Results.Problem("Контрагент не найден.", statusCode: 400);
    if (branchId.HasValue && !await db.Branches.AnyAsync(b => b.Id == branchId && b.Active, ct)) return Results.Problem("Филиал не найден.", statusCode: 400);
    if (x.ResponsibleId.HasValue && !await db.Users.AnyAsync(u => u.Id == x.ResponsibleId && u.Active, ct)) return Results.Problem("Сотрудник не найден.", statusCode: 400);
    await using var tx = await db.Database.BeginTransactionAsync(ct);
    var settlement = new Settlement
    {
        CounterpartyId = party.Id, CounterpartyNameSnapshot = party.Name, Direction = direction, BasisType = basis, BasisReference = reference, TotalAmount = x.TotalAmount,
        DueDate = x.DueDate, BranchId = branchId, ResponsibleId = x.ResponsibleId, RequestKey = x.RequestKey ?? Guid.NewGuid(), CreatedBy = actor
    };
    db.Settlements.Add(settlement);
    await db.SaveChangesAsync(ct);
    await audit.Add(actor, "settlement_created", "settlement", settlement.Id, new { settlement.CounterpartyId, settlement.Direction, settlement.BasisType, settlement.BasisReference, settlement.TotalAmount, settlement.BranchId, settlement.ResponsibleId });
    await tx.CommitAsync(ct);
    return Results.Created($"/api/settlements/{settlement.Id}", SettlementView(settlement));
});
app.MapPut("/api/settlements/{id:long}/responsible", [Authorize(Roles = DebtWriters)] async (long id, ResponsibleInput x, HttpContext ctx, CashDb db, Audit audit, ICashboxAccess access) =>
{
    var ct = ctx.RequestAborted;
    if (x.ResponsibleId.HasValue && !await db.Users.AnyAsync(u => u.Id == x.ResponsibleId && u.Active, ct)) return Results.Problem("Сотрудник не найден.", statusCode: 400);
    await using var tx = await db.Database.BeginTransactionAsync(ct);
    var settlement = await LockSettlement(db, id, ctx, access);
    if (settlement is null) return Results.NotFound();
    if (settlement.Status is "paid" or "cancelled") return Results.Problem("Задолженность уже закрыта.", statusCode: 409);
    var before = settlement.ResponsibleId;
    settlement.ResponsibleId = x.ResponsibleId;
    await db.SaveChangesAsync(ct);
    await audit.Add(ctx.UserId(), "settlement_responsible_changed", "settlement", id, new { before, after = x.ResponsibleId });
    await tx.CommitAsync(ct);
    return Results.NoContent();
});
app.MapPost("/api/settlements/{id:long}/cancel", [Authorize(Roles = Admin + "," + Accountant)] async (long id, CancelInput x, HttpContext ctx, CashDb db, Audit audit, ICashboxAccess access) =>
{
    var reason = CancelReason(x);
    await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
    var settlement = await LockSettlement(db, id, ctx, access);
    if (settlement is null) return Results.NotFound();
    if (settlement.Status != "open" || settlement.PaidAmount != 0)
        return Results.Problem("Отменить можно только неоплаченную задолженность. Сначала сторнируйте платежи.", statusCode: 409);
    (settlement.Status, settlement.CancelReason, settlement.CancelledAt, settlement.CancelledBy) = ("cancelled", reason, DateTime.UtcNow, ctx.UserId());
    await db.SaveChangesAsync(ctx.RequestAborted);
    await audit.Add(ctx.UserId(), "settlement_cancelled", "settlement", id, new { reason, settlement.TotalAmount });
    await tx.CommitAsync(ctx.RequestAborted);
    return Results.NoContent();
});
app.MapGet("/api/settlements/{id:long}/history", [Authorize(Roles = DebtReaders)] async (long id, CashDb db, HttpContext ctx, ICashboxAccess access) =>
{
    var branches = await BranchScope.Allowed(ctx, db, access);
    if (!await db.Settlements.Visible(branches).AnyAsync(x => x.Id == id, ctx.RequestAborted)) return Results.NotFound();
    var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
    var accounts = await (await VisibleAccounts(ctx, db, access)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
    // V10: платёж — кассовый документ доступной кассы или банковская строка видимого счёта.
    return Results.Ok(await db.PaymentAllocations.AsNoTracking().Where(x => x.SettlementId == id && (x.OperationId != null && allowed.Contains(x.Operation!.CashboxId) || x.BankTransactionId != null && accounts.Contains(x.BankTransaction!.BankAccountId))).OrderBy(x => x.CreatedAt)
        .Select(x => new { x.Id, x.SettlementId, x.OperationId, x.BankTransactionId, x.Amount, x.CreatedAt, operationType = x.Operation != null ? x.Operation.Type : x.BankTransaction!.Type, cashboxId = x.Operation != null ? (long?)x.Operation.CashboxId : null, bankAccountId = x.BankTransaction != null ? (long?)x.BankTransaction.BankAccountId : null, documentNumber = x.Operation != null ? x.Operation.DocumentNumber : x.BankTransaction!.Number }).ToListAsync(ctx.RequestAborted));
});

app.MapPost("/api/settlements/{id:long}/allocate", [Authorize(Roles = Admin + "," + Accountant + ",manager")] async (long id, PaymentAllocationInput x, HttpContext ctx, CashDb db, Audit audit) =>
{
    if(!Money.IsValid(x.Amount))return Results.BadRequest();
    // V10: тот же порядок блокировок, что и при проведении сторно (операция → задолженность), иначе встречные
    // распределение и сторно одного платежа взаимно блокировались. Serializable — как у остальных денежных записей.
    await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ctx.RequestAborted);
    var operation=await db.Operations.FromSqlInterpolated($"SELECT * FROM \"Operations\" WHERE \"Id\"={x.OperationId} FOR UPDATE").SingleOrDefaultAsync(ctx.RequestAborted);
    var settlement=await LockSettlement(db,id,ctx,ctx.RequestServices.GetRequiredService<ICashboxAccess>()); if(settlement is null)return Results.NotFound(); if(settlement.Status=="cancelled")return Results.Problem("Задолженность отменена.",statusCode:409);
    if(operation is null||operation.Status!="posted"||operation.CounterpartyId!=settlement.CounterpartyId)return Results.Problem("Платёж должен быть проведён и принадлежать тому же контрагенту.",statusCode:400); await ctx.RequestServices.GetRequiredService<ICashboxAccess>().Require(ctx.UserId(),operation.CashboxId,ctx.RequestAborted);
    if(operation.IsReversal||operation.ReversalId.HasValue)return Results.Problem("Сторнированный документ нельзя использовать для погашения долга.",statusCode:409);
    var expectedType=settlement.Direction=="receivable"?"income":"expense"; if(operation.Type!=expectedType)return Results.Problem("Направление платежа не соответствует задолженности.",statusCode:400);
    if(await db.PaymentAllocations.AnyAsync(a=>a.SettlementId==id&&a.OperationId==x.OperationId,ctx.RequestAborted))return Results.Problem("Этот платёж уже учтён в задолженности.",statusCode:409);
    var alreadyAllocated=await db.PaymentAllocations.Where(a=>a.OperationId==x.OperationId).SumAsync(a=>(decimal?)a.Amount,ctx.RequestAborted)??0m;
    if(settlement.PaidAmount+x.Amount>settlement.TotalAmount||alreadyAllocated+x.Amount>operation.Amount)return Results.Problem("Сумма платежа превышает остаток задолженности или нераспределённую сумму операции.",statusCode:409);
    var allocation=new PaymentAllocation{SettlementId=id,OperationId=x.OperationId,Amount=x.Amount,CreatedBy=ctx.UserId()}; settlement.PaidAmount+=x.Amount; settlement.Status=SettlementRules.StatusFor(settlement.TotalAmount,settlement.PaidAmount); db.PaymentAllocations.Add(allocation); await db.SaveChangesAsync(ctx.RequestAborted); await audit.Add(ctx.UserId(),"settlement_payment_allocated","settlement",id,new{allocation.OperationId,allocation.Amount,settlement.PaidAmount,settlement.Status}); await tx.CommitAsync(ctx.RequestAborted); return Results.Ok(new{settlement.Id,settlement.TotalAmount,settlement.PaidAmount,remaining=settlement.TotalAmount-settlement.PaidAmount,settlement.Status});
});
}
}
