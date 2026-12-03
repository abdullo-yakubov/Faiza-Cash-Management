using FaizaCash.Application;
using FaizaCash.Domain;
using FaizaCash.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaCash.Api;

// Путь денег торгового представителя: collected -> handed_over -> accepted.
// При приёме создаётся и проводится приходный документ, поэтому остаток кассы всегда учитывает принятые деньги.
public static partial class ApiEndpoints
{
    private const string ReceiptCategory = "Поступления от торговых представителей";

    static void MapReceipt(WebApplication app, IConfiguration configuration)
    {
        app.MapGet("/api/representative-receipts", [Authorize] async (CashDb db, Guid? representativeId, string? status, HttpContext ctx, ICashboxAccess access) =>
        {
            var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            var rows = await (
                from receipt in db.RepresentativeReceipts.AsNoTracking()
                join person in db.Users on receipt.RepresentativeId equals person.Id
                join operation in db.Operations on receipt.OperationId equals (long?)operation.Id into documents
                from document in documents.DefaultIfEmpty()
                where allowed.Contains(receipt.CashboxId)
                    && (!representativeId.HasValue || receipt.RepresentativeId == representativeId)
                    && (status == null || receipt.Status == status)
                orderby receipt.CreatedAt descending
                select new
                {
                    receipt.Id, receipt.RepresentativeId, representative = person.FullName, receipt.CounterpartyId,
                    counterparty = receipt.Counterparty.Name, receipt.BasisType, receipt.BasisReference, receipt.Amount,
                    receipt.CashboxId, receipt.Status, receipt.CreatedAt, receipt.HandedOverAt, receipt.AcceptedBy, receipt.CancelReason,
                    receipt.AcceptedAt, receipt.OperationId, documentNumber = document == null ? null : document.DocumentNumber
                }).Take(200).ToListAsync(ctx.RequestAborted);
            return Results.Ok(rows);
        });

        app.MapPost("/api/representative-receipts", [Authorize(Roles = Admin + "," + Accountant + "," + Manager)] async (RepresentativeReceiptInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var reference = x.BasisReference?.Trim();
            if (!Money.IsValid(x.Amount) || x.RequestKey == Guid.Empty || string.IsNullOrEmpty(reference) || reference.Length > 120 || reference.Contains('\0')
                || x.BasisType is not ("order" or "delivery" or "return" or "manual"))
                return Results.Problem("Проверьте сумму, основание и номер документа.", statusCode: 400);
            await access.Require(ctx.UserId(), x.CashboxId, ctx.RequestAborted);
            var existing = await db.RepresentativeReceipts.AsNoTracking().SingleOrDefaultAsync(r => r.CreatedBy == ctx.UserId() && r.RequestKey == x.RequestKey, ctx.RequestAborted);
            if (existing is not null)
                return existing.RepresentativeId == x.RepresentativeId && existing.CounterpartyId == x.CounterpartyId
                    && existing.CashboxId == x.CashboxId && existing.Amount == x.Amount && existing.BasisType == x.BasisType && existing.BasisReference == reference
                    ? Results.Ok(ReceiptView(existing))
                    : Results.Problem("Ключ уже использован для другого запроса.", statusCode: 409);
            if (!await db.Users.AnyAsync(u => u.Id == x.RepresentativeId && u.Active, ctx.RequestAborted))
                return Results.Problem("Сотрудник не найден.", statusCode: 400);
            if (!await db.Counterparties.AnyAsync(c => c.Id == x.CounterpartyId && c.Active && c.Kind == "client", ctx.RequestAborted))
                return Results.Problem("Выберите активную торговую точку с типом «Клиент».", statusCode: 400);
            if (!await db.Cashboxes.AnyAsync(c => c.Id == x.CashboxId && c.Active, ctx.RequestAborted))
                return Results.Problem("Касса неактивна", statusCode: 409);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var receipt = new RepresentativeReceipt
            {
                RepresentativeId = x.RepresentativeId, CounterpartyId = x.CounterpartyId, BasisType = x.BasisType,
                BasisReference = reference, Amount = x.Amount, CashboxId = x.CashboxId, RequestKey = x.RequestKey, CreatedBy = ctx.UserId()
            };
            db.RepresentativeReceipts.Add(receipt);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "representative_receipt_created", "representative_receipt", receipt.Id, new { x.RepresentativeId, x.CounterpartyId, x.Amount });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Created($"/api/representative-receipts/{receipt.Id}", ReceiptView(receipt));
        });

        app.MapPost("/api/representative-receipts/{id:long}/handover", [Authorize(Roles = Admin + "," + Accountant + "," + Manager)] async (long id, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var receipt = await LockReceipt(db, id, ctx.RequestAborted);
            if (receipt is null) return Results.NotFound();
            await access.Require(ctx.UserId(), receipt.CashboxId, ctx.RequestAborted);
            if (receipt.Status != "collected") return Results.Problem("Деньги по этой расписке уже переданы.", statusCode: 409);
            receipt.Status = "handed_over";
            receipt.HandedOverAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "representative_receipt_handed_over", "representative_receipt", id, new { });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(ReceiptView(receipt));
        });

        app.MapPost("/api/representative-receipts/{id:long}/accept", [Authorize(Roles = Admin + "," + Accountant + ",cashier")] async (long id, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit, ILedgerService ledger) =>
        {
            var ct = ctx.RequestAborted;
            var actor = ctx.UserId();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var receipt = await LockReceipt(db, id, ct);
            if (receipt is null) return Results.NotFound();
            await access.Require(actor, receipt.CashboxId, ct);
            if (receipt.Status != "handed_over") return Results.Problem("Принять можно только переданные кассиру деньги.", statusCode: 409);
            if (receipt.RepresentativeId == actor) return Results.Problem("Нельзя принять в кассу деньги, собранные вами.", statusCode: 403);

            var operation = new CashOperation
            {
                CashboxId = receipt.CashboxId, Date = Local.Today, Type = "income", Amount = receipt.Amount,
                Description = $"Деньги торгового представителя, расписка №{receipt.Id}, основание {receipt.BasisReference}",
                CategoryId = await SystemCategoryId(db, "income", ReceiptCategory, ct), CounterpartyId = receipt.CounterpartyId, CreatedBy = actor
            };
            await CaptureDocumentSnapshot(db, operation, ct);
            db.Operations.Add(operation);
            await db.SaveChangesAsync(ct);
            await ledger.PostWithinTransaction(operation.Id, operation.Version, actor, false, ct);

            receipt.Status = "accepted";
            receipt.AcceptedAt = DateTime.UtcNow;
            receipt.AcceptedBy = actor;
            receipt.OperationId = operation.Id;
            await db.SaveChangesAsync(ct);
            await audit.Add(actor, "representative_receipt_accepted", "representative_receipt", id, new { operation.DocumentNumber, receipt.Amount });
            await tx.CommitAsync(ct);
            return Results.Ok(ReceiptView(receipt));
        });

        app.MapPost("/api/representative-receipts/{id:long}/cancel", [Authorize(Roles = Admin + "," + Accountant)] async (long id, CancelInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var reason = CancelReason(x);
            await using var tx = await db.Database.BeginTransactionAsync(ctx.RequestAborted);
            var receipt = await LockReceipt(db, id, ctx.RequestAborted);
            if (receipt is null) return Results.NotFound();
            await access.Require(ctx.UserId(), receipt.CashboxId, ctx.RequestAborted);
            if (receipt.Status is not ("collected" or "handed_over"))
                return Results.Problem("Принятую или отменённую расписку отменить нельзя. Принятые деньги исправляются сторно документа.", statusCode: 409);
            if (receipt.RepresentativeId == ctx.UserId()) return Results.Problem("Нельзя отменить расписку на деньги, полученные вами.", statusCode: 403);
            var before = receipt.Status;
            (receipt.Status, receipt.CancelReason, receipt.CancelledAt, receipt.CancelledBy) = ("cancelled", reason, DateTime.UtcNow, ctx.UserId());
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "representative_receipt_cancelled", "representative_receipt", id, new { before, reason, receipt.Amount });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(ReceiptView(receipt));
        });
    }

    // Ключ запроса не возвращается: его знает только отправитель.
    private static object ReceiptView(RepresentativeReceipt x) => new { x.Id, x.RepresentativeId, x.CounterpartyId, x.BasisType, x.BasisReference, x.Amount, x.CashboxId, x.Status, x.CreatedAt, x.HandedOverAt, x.AcceptedAt, x.OperationId, x.CancelReason };

    private static Task<RepresentativeReceipt?> LockReceipt(CashDb db, long id, CancellationToken ct) =>
        db.RepresentativeReceipts.FromSqlInterpolated($"SELECT * FROM \"RepresentativeReceipts\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct);

    private static async Task<long> SystemCategoryId(CashDb db, string type, string name, CancellationToken ct)
    {
        var category = await db.Categories.Where(c => c.Type == type && c.Name == name).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
        if (category is null)
        {
            category = new Category { Type = type, Name = name };
            db.Categories.Add(category);
            await db.SaveChangesAsync(ct);
        }
        return category.Id;
    }
}
