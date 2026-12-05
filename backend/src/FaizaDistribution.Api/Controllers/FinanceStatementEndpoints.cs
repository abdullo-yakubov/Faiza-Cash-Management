using System.Security.Cryptography;
using System.Text;
using FaizaDistribution.Application;
using FaizaDistribution.Domain;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Импорт банковских выписок (CSV/XLSX): предпросмотр без сохранения, импорт без повторов, сопоставление и банковская сверка.
public static partial class ApiEndpoints
{
    const int MaxStatementBytes = 5 * 1024 * 1024;

    static (byte[] Bytes, IReadOnlyList<StatementRow> Rows, IReadOnlyList<StatementError> Errors) ParseStatement(StatementUploadInput x)
    {
        if (string.IsNullOrEmpty(x.ContentBase64) || x.ContentBase64.Length > MaxStatementBytes * 4 / 3 + 4) throw new BusinessException("Файл выписки пустой или больше 5 МБ.", 400);
        byte[] bytes;
        try { bytes = Convert.FromBase64String(x.ContentBase64); } catch (FormatException) { throw new BusinessException("Файл передан в неверной кодировке (ожидается Base64).", 400); }
        var table = XlsxReader.LooksLikeXlsx(bytes) ? XlsxReader.Read(bytes) : StatementParser.SplitCsv(Encoding.UTF8.GetString(bytes));
        var (rows, errors) = StatementParser.Parse(table);
        return (bytes, rows, errors);
    }

    static void MapStatements(WebApplication app)
    {
        var g = app.MapGroup("/api/finance/statements");

        // Предпросмотр: ничего не сохраняет, отмечает повторы уже загруженных строк и предлагает кандидатов для сопоставления.
        g.MapPost("/preview", [Authorize(Roles = FinanceWriters)] async (StatementUploadInput x, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            await RequireAccount(x.BankAccountId, ctx, db, access);
            var (_, rows, errors) = ParseStatement(x);
            var hashes = StatementParser.Hashes(x.BankAccountId, rows);
            var existing = (await db.BankStatementLines.AsNoTracking().Where(l => l.BankAccountId == x.BankAccountId && hashes.Contains(l.Hash)).Select(l => l.Hash).ToListAsync(ctx.RequestAborted)).ToHashSet();
            var matched = await db.BankStatementLines.Where(l => l.BankAccountId == x.BankAccountId && l.BankTransactionId != null).Select(l => l.BankTransactionId!.Value).ToListAsync(ctx.RequestAborted);
            var from = rows.Count == 0 ? DateOnly.MinValue : rows.Min(r => r.Date).AddDays(-3);
            var to = rows.Count == 0 ? DateOnly.MinValue : rows.Max(r => r.Date).AddDays(3);
            var candidates = await db.BankTransactions.AsNoTracking().Where(t => t.BankAccountId == x.BankAccountId && t.Date >= from && t.Date <= to && t.ReversalId == null && t.Kind != "reversal" && !matched.Contains(t.Id))
                .Select(t => new { t.Id, t.Date, t.Type, t.Amount, t.Number }).ToListAsync(ctx.RequestAborted);
            var preview = rows.Select((r, i) => new
            {
                line = r.LineNumber, r.Date, r.Type, r.Amount, r.Description, r.Reference, counterparty = r.CounterpartyName, duplicate = existing.Contains(hashes[i]),
                candidate = candidates.Where(c => c.Type == r.Type && c.Amount == r.Amount && Math.Abs(c.Date.DayNumber - r.Date.DayNumber) <= 3).OrderBy(c => Math.Abs(c.Date.DayNumber - r.Date.DayNumber)).Select(c => new { c.Id, c.Number, c.Date }).FirstOrDefault()
            }).ToList();
            return Results.Ok(new
            {
                rows = preview, errors, total = rows.Count, duplicates = preview.Count(p => p.duplicate),
                income = rows.Where(r => r.Type == "income").Sum(r => r.Amount), expense = rows.Where(r => r.Type == "expense").Sum(r => r.Amount)
            });
        });

        // Импорт: при ошибках разбора файл не принимается целиком; повторы пропускаются, повтор запроса возвращает тот же импорт.
        g.MapPost("/import", [Authorize(Roles = FinanceWriters)] async (StatementUploadInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var account = await RequireAccount(x.BankAccountId, ctx, db, access);
            if (x.RequestKey == Guid.Empty) return Results.Problem("Требуется ключ запроса.", statusCode: 400);
            if (x.ClosingBalance.HasValue && !(x.ClosingBalance >= -9999999999999999.99m && x.ClosingBalance <= 9999999999999999.99m && decimal.Round(x.ClosingBalance.Value, 2) == x.ClosingBalance)) return Results.Problem("Некорректный остаток по выписке.", statusCode: 400);
            var fileName = string.IsNullOrWhiteSpace(x.FileName) ? "statement" : FinanceLedger.Text(x.FileName, 200, "Имя файла — до 200 символов.");
            var (bytes, rows, errors) = ParseStatement(x);
            var fileHash = Convert.ToHexString(SHA256.HashData(bytes));
            var me = ctx.UserId();
            var saved = await db.BankStatementImports.AsNoTracking().SingleOrDefaultAsync(i => i.CreatedBy == me && i.RequestKey == x.RequestKey, ctx.RequestAborted);
            if (saved is not null)
                return saved.FileHash == fileHash && saved.BankAccountId == x.BankAccountId ? Results.Ok(saved) : Results.Problem("Ключ уже использован для другого запроса.", statusCode: 409);
            if (errors.Count > 0) return Results.BadRequest(new { title = "Выписка содержит ошибки. Исправьте файл и загрузите снова.", errors });
            if (rows.Count == 0) return Results.Problem("В выписке нет строк.", statusCode: 400);
            var hashes = StatementParser.Hashes(x.BankAccountId, rows);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var existing = (await db.BankStatementLines.Where(l => l.BankAccountId == x.BankAccountId && hashes.Contains(l.Hash)).Select(l => l.Hash).ToListAsync(ctx.RequestAborted)).ToHashSet();
            var import = new BankStatementImport
            {
                BankAccountId = x.BankAccountId, FileName = fileName, FileHash = fileHash, PeriodFrom = rows.Min(r => r.Date), PeriodTo = rows.Max(r => r.Date),
                ClosingBalance = x.ClosingBalance, LineCount = rows.Count - existing.Count, DuplicateCount = existing.Count, RequestKey = x.RequestKey, CreatedBy = me
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync(ctx.RequestAborted);
            for (var i = 0; i < rows.Count; i++)
            {
                if (existing.Contains(hashes[i])) continue;
                var r = rows[i];
                db.BankStatementLines.Add(new BankStatementLine { ImportId = import.Id, BankAccountId = x.BankAccountId, Date = r.Date, Type = r.Type, Amount = r.Amount, Description = r.Description, Reference = r.Reference, CounterpartyName = r.CounterpartyName, Hash = hashes[i] });
            }
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(me, "bank_statement_imported", "bank_statement_import", import.Id, new { import.FileName, import.LineCount, import.DuplicateCount, import.PeriodFrom, import.PeriodTo }, new AuditScope(BranchId: account.BranchId));
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Created($"/api/finance/statements/{import.Id}", import);
        });

        g.MapGet("", [Authorize(Roles = FinanceReaders)] async (long accountId, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            await RequireAccount(accountId, ctx, db, access);
            return Results.Ok(await db.BankStatementImports.AsNoTracking().Where(i => i.BankAccountId == accountId).OrderByDescending(i => i.Id).Take(200)
                .Select(i => new { i.Id, i.FileName, i.PeriodFrom, i.PeriodTo, i.ClosingBalance, i.LineCount, i.DuplicateCount, i.CreatedAt }).ToListAsync(ctx.RequestAborted));
        });

        g.MapGet("/lines", [Authorize(Roles = FinanceReaders)] async (long accountId, string? status, HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            await RequireAccount(accountId, ctx, db, access);
            if (status is not (null or "unmatched" or "matched" or "ignored")) return Results.Problem("Некорректный статус.", statusCode: 400);
            var query = db.BankStatementLines.AsNoTracking().Where(l => l.BankAccountId == accountId && (status == null || l.Status == status));
            return await Paged(query.OrderBy(l => l.Date).ThenBy(l => l.Id), page, pageSize, l => new { l.Id, l.ImportId, l.Date, l.Type, l.Amount, l.Description, l.Reference, l.CounterpartyName, l.Status, l.BankTransactionId, l.Note, l.MatchedAt });
        });

        // Сопоставление строки выписки: link — с существующей банковской строкой, create — провести новую по данным выписки, ignore — пропустить с пояснением.
        g.MapPost("/lines/{id:long}/match", [Authorize(Roles = FinanceWriters)] async (long id, StatementMatchInput x, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking, Audit audit) =>
        {
            var line = await db.BankStatementLines.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, ctx.RequestAborted);
            if (line is null) return Results.NotFound();
            await RequireAccount(line.BankAccountId, ctx, db, access);
            var action = x.Action?.Trim().ToLowerInvariant();
            long? transactionId = x.BankTransactionId;
            if (action == "create")
            {
                if (x.RequestKey is not { } key || key == Guid.Empty) return Results.Problem("Требуется ключ запроса.", statusCode: 400);
                if (line.Status != "unmatched") return Results.Problem("Строка выписки уже обработана.", statusCode: 409);
                // Проведение идемпотентно по ключу: повтор после сбоя на шаге связывания вернёт ту же банковскую строку.
                var posted = await banking.Post(new BankTransactionInput(line.BankAccountId, line.Date, line.Type == "income" ? "receipt" : "payment", line.Amount,
                    string.IsNullOrWhiteSpace(line.Description) ? "Операция по выписке" : line.Description, line.Reference, x.CounterpartyId, x.CategoryId, key), ctx.UserId(), ctx.RequestAborted);
                transactionId = posted.Value.Id;
                action = "link";
            }
            if (action is not ("link" or "ignore")) return Results.Problem("Действие: link, create или ignore.", statusCode: 400);
            var note = string.IsNullOrWhiteSpace(x.Note) ? null : FinanceLedger.Text(x.Note, 500, "Пояснение — до 500 символов.");
            if (action == "ignore" && note is null) return Results.Problem("Укажите, почему строка выписки пропускается.", statusCode: 400);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var locked = await db.BankStatementLines.FromSqlInterpolated($"SELECT * FROM \"BankStatementLines\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ctx.RequestAborted);
            if (locked.Status != "unmatched") return Results.Problem("Строка выписки уже обработана.", statusCode: 409);
            if (action == "link")
            {
                var t = await db.BankTransactions.AsNoTracking().SingleOrDefaultAsync(b => b.Id == transactionId, ctx.RequestAborted);
                if (t is null || t.BankAccountId != locked.BankAccountId) return Results.Problem("Банковская строка не найдена на этом счёте.", statusCode: 400);
                if (t.Type != locked.Type || t.Amount != locked.Amount) return Results.Problem("Направление и сумма банковской строки должны совпадать со строкой выписки.", statusCode: 409);
                if (t.ReversalId.HasValue || t.Kind == "reversal") return Results.Problem("Сторнированную операцию нельзя сопоставить с выпиской.", statusCode: 409);
                if (await db.BankStatementLines.AnyAsync(l => l.BankTransactionId == t.Id, ctx.RequestAborted)) return Results.Problem("Банковская строка уже сопоставлена с другой строкой выписки.", statusCode: 409);
                (locked.Status, locked.BankTransactionId) = ("matched", t.Id);
            }
            else locked.Status = "ignored";
            (locked.MatchedBy, locked.MatchedAt, locked.Note) = (ctx.UserId(), DateTime.UtcNow, note);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "bank_statement_line_" + locked.Status, "bank_statement_line", id, new { locked.BankTransactionId, locked.Amount, note });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.Ok(new { locked.Id, locked.Status, locked.BankTransactionId, locked.Note });
        });

        g.MapPost("/lines/{id:long}/unmatch", [Authorize(Roles = FinanceWriters)] async (long id, TransitNoteInput x, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var note = FinanceLedger.Text(x.Note, 500, "Укажите причину отмены сопоставления.");
            var accountId = await db.BankStatementLines.Where(l => l.Id == id).Select(l => (long?)l.BankAccountId).SingleOrDefaultAsync(ctx.RequestAborted);
            if (accountId is null) return Results.NotFound();
            await RequireAccount(accountId.Value, ctx, db, access);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ctx.RequestAborted);
            var line = await db.BankStatementLines.FromSqlInterpolated($"SELECT * FROM \"BankStatementLines\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ctx.RequestAborted);
            if (line.Status == "unmatched") return Results.Problem("Строка не сопоставлена.", statusCode: 409);
            var before = line.BankTransactionId;
            (line.Status, line.BankTransactionId, line.MatchedBy, line.MatchedAt, line.Note) = ("unmatched", null, null, null, note);
            await db.SaveChangesAsync(ctx.RequestAborted);
            await audit.Add(ctx.UserId(), "bank_statement_line_unmatched", "bank_statement_line", id, new { before, note });
            await tx.CommitAsync(ctx.RequestAborted);
            return Results.NoContent();
        });

        // Банковская сверка: остаток по учёту против остатка по последней выписке и несопоставленные строки с обеих сторон.
        app.MapGet("/api/finance/bank-accounts/{id:long}/reconciliation", [Authorize(Roles = FinanceReaders)] async (long id, DateOnly? date, HttpContext ctx, CashDb db, ICashboxAccess access, IBankingService banking) =>
        {
            var account = await RequireAccount(id, ctx, db, access);
            var on = date ?? Local.Today;
            var book = (await banking.Balances([id], on, ctx.RequestAborted)).GetValueOrDefault(id);
            var statement = await db.BankStatementImports.AsNoTracking().Where(i => i.BankAccountId == id && i.ClosingBalance != null && i.PeriodTo <= on).OrderByDescending(i => i.PeriodTo).ThenByDescending(i => i.Id).FirstOrDefaultAsync(ctx.RequestAborted);
            var unmatchedLines = await db.BankStatementLines.AsNoTracking().Where(l => l.BankAccountId == id && l.Status == "unmatched" && l.Date <= on)
                .Select(l => new { l.Id, l.Date, l.Type, l.Amount, l.Description }).ToListAsync(ctx.RequestAborted);
            var matchedIds = db.BankStatementLines.Where(l => l.BankTransactionId != null).Select(l => l.BankTransactionId!.Value);
            var from = statement?.PeriodFrom ?? account.OpeningDate;
            var unmatchedTransactions = await db.BankTransactions.AsNoTracking()
                .Where(t => t.BankAccountId == id && t.Date >= from && t.Date <= on && !matchedIds.Contains(t.Id) && t.ReversalId == null && t.Kind != "reversal")
                .Select(t => new { t.Id, t.Number, t.Date, t.Type, t.Amount, t.Description }).ToListAsync(ctx.RequestAborted);
            var statementBalance = statement?.ClosingBalance;
            var bookAtStatement = statement is null ? (decimal?)null : (await banking.Balances([id], statement.PeriodTo!.Value, ctx.RequestAborted)).GetValueOrDefault(id);
            return Results.Ok(new
            {
                accountId = id, date = on, bookBalance = book, statement = statement is null ? null : new { statement.Id, statement.PeriodTo, statement.ClosingBalance },
                bookAtStatementDate = bookAtStatement, difference = statementBalance.HasValue ? statementBalance - bookAtStatement : null,
                reconciled = statementBalance.HasValue && statementBalance == bookAtStatement && unmatchedLines.Count == 0,
                unmatchedLines, unmatchedTransactions
            });
        });
    }
}
