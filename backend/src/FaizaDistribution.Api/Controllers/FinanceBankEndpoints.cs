using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Банк V10: справочник банков и валют, расчётные счета, банковский журнал, переводы, внесение и снятие наличных.
public static partial class ApiEndpoints
{
    static object BankTransactionView(BankTransaction x) => new
    {
        x.Id, x.Number, x.BankAccountId, x.Date, x.Type, x.Kind, x.Amount, x.Description, x.Reference, x.CounterpartyId, x.CategoryId,
        x.BankTransferId, x.CashBankMovementId, x.CashTransitId, x.ReversalOfId, x.ReversalId, x.ReversalReason, x.CreatedAt
    };
    static object BankTransferView(BankTransfer x) => new { x.Id, x.Number, x.SourceAccountId, x.TargetAccountId, x.Date, x.Amount, x.TargetAmount, x.Rate, x.Description, x.SourceTransactionId, x.TargetTransactionId, x.CreatedAt };
    static object CashBankView(CashBankMovement x) => new { x.Id, x.Number, x.Direction, x.CashboxId, x.BankAccountId, x.Date, x.Amount, x.Description, x.OperationId, x.BankTransactionId, x.CreatedAt };

    static void MapBanking(WebApplication app)
    {
        var g = app.MapGroup("/api/finance");

        g.MapPost("/currencies", [Authorize(Roles = FinanceWriters)] async (CurrencyInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var code = x.Code?.Trim().ToUpperInvariant();
            var name = FinanceLedger.Text(x.Name, 100, "Укажите название валюты.");
            if (code is null || !Regex.IsMatch(code, "^[A-Z]{3}$")) return Results.Problem("Код валюты — три латинские буквы (ISO 4217).", statusCode: 400);
            if (await db.Currencies.AnyAsync(c => c.Code == code, ctx.RequestAborted)) return Results.Problem("Такая валюта уже есть.", statusCode: 409);
            var currency = new Currency { Code = code, Name = name };
            db.Currencies.Add(currency);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "currency_created", "currency", currency.Id, new { code, name });
            return Results.Created($"/api/currencies", currency);
        });

        g.MapGet("/banks", [Authorize(Roles = FinanceReaders)] async (CashDb db, HttpContext ctx) =>
            Results.Ok(await db.Banks.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ctx.RequestAborted)));
        g.MapPost("/banks", [Authorize(Roles = FinanceWriters)] async (BankInput x, CashDb db, Audit audit, HttpContext ctx) =>
        {
            var name = FinanceLedger.Text(x.Name, 200, "Укажите название банка (до 200 символов).");
            var bic = string.IsNullOrWhiteSpace(x.Bic) ? null : x.Bic.Trim();
            if (bic is not null && !Regex.IsMatch(bic, "^[A-Z0-9]{6,20}$")) return Results.Problem("БИК — от 6 до 20 латинских букв и цифр.", statusCode: 400);
            var bank = new Bank { Name = name, Bic = bic };
            db.Banks.Add(bank);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "bank_created", "bank", bank.Id, new { name });
            return Results.Created($"/api/finance/banks/{bank.Id}", bank);
        });

        g.MapGet("/bank-accounts", [Authorize(Roles = FinanceReaders)] async (HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking, DateOnly? date) =>
        {
            var on = date ?? Local.Today;
            var rows = await (await VisibleAccounts(ctx, db, access)).OrderBy(a => a.Name)
                .Select(a => new { a.Id, a.Name, a.Number, a.BankId, bank = a.Bank.Name, a.CurrencyId, currency = a.Currency.Code, a.BranchId, branch = a.Branch.Name, a.OpeningBalance, a.OpeningDate, a.Active })
                .ToListAsync(ctx.RequestAborted);
            var balances = await banking.Balances(rows.Select(r => r.Id).ToArray(), on, ctx.RequestAborted);
            return Results.Ok(rows.Select(r => new { r.Id, r.Name, r.Number, r.BankId, r.bank, r.CurrencyId, r.currency, r.BranchId, r.branch, r.OpeningBalance, r.OpeningDate, r.Active, balance = balances.GetValueOrDefault(r.Id), date = on }));
        });
        g.MapPost("/bank-accounts", [Authorize(Roles = FinanceWriters)] async (BankAccountInput x, HttpContext ctx, CashDb db, Audit audit, ICashboxAccess access) =>
        {
            var name = FinanceLedger.Text(x.Name, 200, "Укажите название счёта.");
            var number = x.Number?.Replace(" ", "").Trim().ToUpperInvariant();
            if (number is null || !Regex.IsMatch(number, "^[A-Z0-9]{8,34}$")) return Results.Problem("Номер счёта — от 8 до 34 латинских букв и цифр.", statusCode: 400);
            if (!Money.IsValidBalance(x.OpeningBalance) || x.OpeningDate == DateOnly.MinValue || x.OpeningDate > Local.Today) return Results.Problem("Проверьте начальный остаток и его дату.", statusCode: 400);
            await RequireBranch(x.BranchId, ctx, db, access);
            if (!await db.Banks.AnyAsync(b => b.Id == x.BankId && b.Active, ctx.RequestAborted)) return Results.Problem("Банк не найден.", statusCode: 400);
            if (!await db.Currencies.AnyAsync(c => c.Id == x.CurrencyId, ctx.RequestAborted)) return Results.Problem("Валюта не найдена.", statusCode: 400);
            if (!await db.Branches.AnyAsync(b => b.Id == x.BranchId && b.Active, ctx.RequestAborted)) return Results.Problem("Филиал не найден.", statusCode: 400);
            var account = new BankAccount { BankId = x.BankId, Name = name, Number = number, CurrencyId = x.CurrencyId, BranchId = x.BranchId, OpeningBalance = x.OpeningBalance, OpeningDate = x.OpeningDate, CreatedBy = ctx.UserId() };
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "bank_account_created", "bank_account", account.Id, new { name, x.CurrencyId, x.BranchId, x.OpeningBalance, x.OpeningDate }, new AuditScope(BranchId: x.BranchId));
            return Results.Created($"/api/finance/bank-accounts/{account.Id}", new { account.Id, account.Name, account.Number, account.BankId, account.CurrencyId, account.BranchId, account.OpeningBalance, account.OpeningDate, account.Active });
        });
        // Закрытие счёта: только с нулевым остатком, проведённые строки остаются в журнале.
        g.MapPost("/bank-accounts/{id:long}/close", [Authorize(Roles = FinanceWriters)] async (long id, HttpContext ctx, CashDb db, Audit audit, ICashboxAccess access, IBankingService banking) =>
        {
            await RequireAccount(id, ctx, db, access);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var locked = (await FinanceLedger.LockAccounts(db, [id], ctx.RequestAborted))[0];
            var balance = BalanceRules.BalanceAt(locked.Account.OpeningBalance, locked.Ledger, DateOnly.MaxValue);
            if (balance != 0) return Results.Problem("Закрыть можно только счёт с нулевым остатком.", statusCode: 409);
            if (await db.CashTransits.AnyAsync(t => t.TargetBankAccountId == id && t.Status == TransitRules.InTransit, ctx.RequestAborted)) return Results.Problem("На счёт едет инкассация. Дождитесь приёма.", statusCode: 409);
            locked.Account.Active = false;
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "bank_account_closed", "bank_account", id, new { }, new AuditScope(BranchId: locked.Account.BranchId));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.NoContent();
        });

        g.MapGet("/bank-transactions", [Authorize(Roles = FinanceReaders)] async (long accountId, DateOnly? from, DateOnly? to, string? kind, HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            await RequireAccount(accountId, ctx, db, access);
            var query = db.BankTransactions.AsNoTracking().Where(t => t.BankAccountId == accountId && (!from.HasValue || t.Date >= from) && (!to.HasValue || t.Date <= to) && (kind == null || t.Kind == kind));
            return await Paged(query.OrderByDescending(t => t.Date).ThenByDescending(t => t.PostingSeq), page, pageSize, BankTransactionView);
        });
        g.MapPost("/bank-transactions", [Authorize(Roles = FinanceWriters)] async (BankTransactionInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking, PaymentRequestService requests) =>
        {
            await RequireAccount(x.BankAccountId, ctx, db, access);
            // V10: крупный платёж (порог организации или правила согласования) проводится только через заявку на платёж.
            if (x.Kind?.Trim().ToLowerInvariant() is "payment" or "fee" && Money.IsValid(x.Amount) && await requests.LevelsForDirect(x.BankAccountId, ctx.UserId(), x.CategoryId, x.Amount, ctx.RequestAborted) > 0)
                return Results.Problem("Платёж требует согласования. Оформите заявку на платёж.", statusCode: 409, extensions: new Dictionary<string, object?> { ["code"] = "approval_required" });
            var result = await banking.Post(x, ctx.UserId(), ctx.RequestAborted);
            return result.Replayed ? Results.Ok(BankTransactionView(result.Value)) : Results.Created($"/api/finance/bank-transactions/{result.Value.Id}", BankTransactionView(result.Value));
        });
        g.MapPost("/bank-transactions/{id:long}/reversals", [Authorize(Roles = FinanceWriters)] async (long id, BankReversalInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking) =>
        {
            var accountId = await db.BankTransactions.Where(t => t.Id == id).Select(t => (long?)t.BankAccountId).SingleOrDefaultAsync(ctx.RequestAborted);
            if (accountId is null) return Results.NotFound();
            await RequireAccount(accountId.Value, ctx, db, access);
            var result = await banking.Reverse(id, x, ctx.UserId(), ctx.RequestAborted);
            return result.Replayed ? Results.Ok(BankTransactionView(result.Value)) : Results.Created($"/api/finance/bank-transactions/{result.Value.Id}", BankTransactionView(result.Value));
        });

        g.MapGet("/bank-transfers", [Authorize(Roles = FinanceReaders)] async (HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            var visible = await (await VisibleAccounts(ctx, db, access)).Select(a => a.Id).ToListAsync(ctx.RequestAborted);
            return await Paged(db.BankTransfers.AsNoTracking().Where(t => visible.Contains(t.SourceAccountId) && visible.Contains(t.TargetAccountId)).OrderByDescending(t => t.Id), page, pageSize, BankTransferView);
        });
        g.MapPost("/bank-transfers", [Authorize(Roles = FinanceWriters)] async (BankTransferInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking) =>
        {
            await RequireAccount(x.SourceAccountId, ctx, db, access);
            await RequireAccount(x.TargetAccountId, ctx, db, access);
            var result = await banking.Transfer(x, ctx.UserId(), ctx.RequestAborted);
            return result.Replayed ? Results.Ok(BankTransferView(result.Value)) : Results.Created($"/api/finance/bank-transfers/{result.Value.Id}", BankTransferView(result.Value));
        });

        g.MapGet("/cash-bank", [Authorize(Roles = FinanceReaders)] async (HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            var boxes = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
            return await Paged(db.CashBankMovements.AsNoTracking().Where(m => boxes.Contains(m.CashboxId)).OrderByDescending(m => m.Id), page, pageSize, CashBankView);
        });
        g.MapPost("/cash-bank", [Authorize(Roles = FinanceWriters)] async (CashBankInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking) =>
        {
            await RequireAccount(x.BankAccountId, ctx, db, access);
            var result = await banking.CashMovement(x, ctx.UserId(), ctx.RequestAborted);
            return result.Replayed ? Results.Ok(CashBankView(result.Value)) : Results.Created($"/api/finance/cash-bank/{result.Value.Id}", CashBankView(result.Value));
        });

        // Банковский журнал за период (CSV).
        g.MapGet("/reports/bank-journal.csv", [Authorize(Roles = FinanceReaders)] async (long accountId, DateOnly from, DateOnly to, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking, Audit audit) =>
        {
            var account = await RequireAccount(accountId, ctx, db, access);
            var rows = await db.BankTransactions.AsNoTracking().Where(t => t.BankAccountId == accountId && t.Date >= from && t.Date <= to).OrderBy(t => t.Date).ThenBy(t => t.PostingSeq).ToListAsync(ctx.RequestAborted);
            ExportLimit(rows.Count);
            var opening = (await banking.Balances([accountId], from.AddDays(-1), ctx.RequestAborted)).GetValueOrDefault(accountId);
            var running = opening;
            var lines = new List<object?[]> { new object?[] { null, null, "Остаток на начало", null, null, null, opening } };
            foreach (var t in rows)
            {
                running += t.Type == "income" ? t.Amount : -t.Amount;
                lines.Add([t.Date, t.Number, t.Description, t.Kind, t.Type == "income" ? t.Amount : null, t.Type == "expense" ? t.Amount : null, running]);
            }
            await audit.Add(ctx.UserId(), "report_exported", "bank_account", accountId, new { report = "bank-journal", from, to, rows = rows.Count }, new AuditScope(BranchId: account.BranchId));
            return Csv.File($"bank-journal-{account.Number}-{from:yyyyMMdd}-{to:yyyyMMdd}.csv", ["Дата", "Номер", "Назначение", "Вид", "Поступление", "Списание", "Остаток"], lines);
        });
    }
}
