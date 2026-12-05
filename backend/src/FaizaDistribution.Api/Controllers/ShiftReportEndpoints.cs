using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using static FaizaDistribution.Application.Texts;

namespace FaizaDistribution.Api;

public static partial class ApiEndpoints
{
    private sealed record ShiftRow(long Id, DateOnly Date, long CashboxId, string Cashbox, string Branch, string Status, decimal Opening, decimal Income, decimal Expense, decimal Expected,
        decimal? Actual, decimal? Difference, string? Note, string OpenedBy, string? ClosedBy);

    static void MapShiftReport(WebApplication app)
    {
        app.MapGet("/api/reports/shifts", [Authorize] async (DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access, int page = 1, int pageSize = 50) =>
        {
            var query = await ShiftRows(from, to, cashboxId, ctx, db, access);
            page = Math.Clamp(page, 1, 1000000); pageSize = Math.Clamp(pageSize, 1, 200);
            var total = await query.CountAsync(ctx.RequestAborted);
            return Results.Ok(new { page, pageSize, total, items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ctx.RequestAborted) });
        });
        foreach (var format in new[] { "csv", "pdf" })
            app.MapGet("/api/reports/shifts." + format, [Authorize] async (DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access, IPdfReport pdf, Audit audit) =>
            {
                var rows = await (await ShiftRows(from, to, cashboxId, ctx, db, access)).Take(10001).ToListAsync(ctx.RequestAborted);
                if (rows.Count > 10000) throw new BusinessException(T("Экспорт ограничен {0} строками. Уточните период или фильтр.", 10000), 413);
                string[] headers = [T("Смена"), T("Дата"), T("Касса"), T("Филиал"), T("Открытие"), T("Приход"), T("Расход"), T("По документам"), T("Фактически"), T("Расхождение"), T("Причина"), T("Открыл"), T("Закрыл")];
                var cells = rows.Select(x => new object?[] { x.Id, x.Date, x.Cashbox, x.Branch, x.Opening, x.Income, x.Expense, x.Expected, x.Actual, x.Difference, x.Note, x.OpenedBy, x.ClosedBy }).ToList();
                await audit.Add(ctx.UserId(), format == "csv" ? "report_exported" : "pdf_exported", "shift_report", null, new { from, to, cashboxId, rows.Count });
                if (format == "csv") return Csv.File("Faiza-Shifts.csv", headers, cells);
                var organization = await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
                var text = cells.Select(row => (IReadOnlyList<string>)row.Select(x => x switch { null => "—", decimal d => Csv.Money(d), DateOnly d => d.ToString("dd.MM.yyyy"), _ => x.ToString()! }).ToArray()).ToList();
                return Results.File(pdf.GenerateTable(organization.Name, T("Отчёт по кассовым сменам"), $"{from:dd.MM.yyyy} — {to:dd.MM.yyyy} · {organization.Currency}", headers, text), "application/pdf", "Faiza-Shifts.pdf");
            });
    }

    private static async Task<IQueryable<ShiftRow>> ShiftRows(DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (from.Year < 2000 || from > to || to.DayNumber - from.DayNumber > 3660) throw new BusinessException("Укажите корректный период отчёта.", 400);
        if (cashboxId.HasValue) await access.Require(ctx.UserId(), cashboxId.Value, ctx.RequestAborted);
        var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        return from s in db.Shifts.AsNoTracking()
               join box in db.Cashboxes on s.CashboxId equals box.Id
               join opener in db.Users on s.OpenedBy equals opener.Id
               join c in db.Users on s.ClosedBy equals (Guid?)c.Id into closers
               from closer in closers.DefaultIfEmpty()
               let income = db.Operations.Where(o => o.ShiftId == s.Id && o.Type == "income").Sum(o => (decimal?)o.Amount) ?? 0m
               let expense = db.Operations.Where(o => o.ShiftId == s.Id && o.Type == "expense").Sum(o => (decimal?)o.Amount) ?? 0m
               where allowed.Contains(s.CashboxId) && (!cashboxId.HasValue || s.CashboxId == cashboxId) && s.Date >= @from && s.Date <= to
               orderby s.Date descending, s.Id descending
               select new ShiftRow(s.Id, s.Date, s.CashboxId, box.Name, box.Branch.Name, s.Status, s.OpeningBalance, income, expense, s.OpeningBalance + income - expense,
                   s.ClosingBalance, s.ClosingDifference, s.ClosingNote, opener.FullName, closer == null ? null : closer.FullName);
    }
}
