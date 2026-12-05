using System.Globalization;
using System.Text;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FaizaDistribution.Api;

// Собрано, передано и принято считаются по датам событий (дни Душанбе), остатки — на конец периода.
public static partial class ApiEndpoints
{
    private const string ReportRoles = Admin + "," + Accountant + "," + Manager + "," + Auditor;
    private sealed record RepresentativeRow(Guid Id, string Name, int Count, decimal Collected, decimal HandedOver, decimal Accepted, decimal OnHand, decimal Awaiting);

    static void MapRepresentativeReport(WebApplication app, IConfiguration configuration)
    {
        app.MapGet("/api/reports/representatives", [Authorize(Roles = ReportRoles)] async (DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access) =>
        {
            var rows = await RepresentativeRows(from, to, cashboxId, ctx, db, access);
            return Results.Ok(new
            {
                from, to, items = rows,
                total = new { count = rows.Sum(x => x.Count), collected = rows.Sum(x => x.Collected), handedOver = rows.Sum(x => x.HandedOver), accepted = rows.Sum(x => x.Accepted), onHand = rows.Sum(x => x.OnHand), awaiting = rows.Sum(x => x.Awaiting) }
            });
        });

        app.MapGet("/api/reports/representatives.csv", [Authorize(Roles = ReportRoles)] async (DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access, Audit audit) =>
        {
            var rows = await RepresentativeRows(from, to, cashboxId, ctx, db, access);
            static string Sum(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
            static string Cell(string value)
            {
                var text = value.TrimStart();
                if (text.Length > 0 && "=+-@\t\r".Contains(text[0])) value = "'" + text;
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            var csv = new StringBuilder(Texts.T("Торговый представитель;Расписок;Собрано;Передано кассиру;Принято в кассу;У представителя на конец;Ждёт приёма на конец") + "\r\n");
            foreach (var x in rows)
                csv.Append(Cell(x.Name)).Append(';').Append(x.Count).Append(';').Append(Sum(x.Collected)).Append(';').Append(Sum(x.HandedOver)).Append(';')
                    .Append(Sum(x.Accepted)).Append(';').Append(Sum(x.OnHand)).Append(';').Append(Sum(x.Awaiting)).Append("\r\n");
            await audit.Add(ctx.UserId(), "report_exported", "report", null, new { report = "representatives", from, to, cashboxId });
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", "Faiza-Representatives.csv");
        });
    }

    static void MapRepresentativePdf(WebApplication app) =>
        app.MapGet("/api/reports/representatives.pdf", [Authorize(Roles = ReportRoles)] async (DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access, IPdfReport pdf, Audit audit) =>
        {
            var rows = await RepresentativeRows(from, to, cashboxId, ctx, db, access);
            var organization = await db.Organizations.AsNoTracking().SingleAsync(ctx.RequestAborted);
            var headers = Texts.T("Торговый представитель;Расписок;Собрано;Передано кассиру;Принято в кассу;У представителя на конец;Ждёт приёма на конец").Split(';');
            var cells = rows.Select(x => (IReadOnlyList<string>)[x.Name, x.Count.ToString(CultureInfo.InvariantCulture), Csv.Money(x.Collected), Csv.Money(x.HandedOver), Csv.Money(x.Accepted), Csv.Money(x.OnHand), Csv.Money(x.Awaiting)]).ToList();
            await audit.Add(ctx.UserId(), "pdf_exported", "report", null, new { report = "representatives", from, to, cashboxId });
            return Results.File(pdf.GenerateTable(organization.Name, Texts.T("Отчёт по торговым представителям"), $"{from:dd.MM.yyyy} — {to:dd.MM.yyyy} · {organization.Currency}", headers, cells), "application/pdf", "Faiza-Representatives.pdf");
        });

    private static async Task<List<RepresentativeRow>> RepresentativeRows(DateOnly from, DateOnly to, long? cashboxId, HttpContext ctx, CashDb db, ICashboxAccess access)
    {
        if (from.Year < 2000 || to.Year > 9000 || from > to || to.DayNumber - from.DayNumber > 3660)
            throw new BusinessException("Укажите корректный период отчёта.", 400);
        var allowed = await access.AllowedCashboxes(ctx.UserId(), ctx.RequestAborted);
        if (cashboxId.HasValue) await access.Require(ctx.UserId(), cashboxId.Value, ctx.RequestAborted);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe");
        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
        // Приём возможен только после передачи, поэтому дата приёма заменяет отсутствующую дату передачи.
        var rows = await db.RepresentativeReceipts.AsNoTracking()
            .Where(x => allowed.Contains(x.CashboxId) && (!cashboxId.HasValue || x.CashboxId == cashboxId) && x.Status != "cancelled" && x.CreatedAt < end)
            .Select(x => new { x.RepresentativeId, x.Amount, x.CreatedAt, HandedOverAt = x.HandedOverAt ?? x.AcceptedAt, x.AcceptedAt })
            .GroupBy(x => x.RepresentativeId)
            .Select(g => new
            {
                Id = g.Key,
                Count = g.Count(x => x.CreatedAt >= start),
                Collected = g.Sum(x => x.CreatedAt >= start ? x.Amount : 0m),
                HandedOver = g.Sum(x => x.HandedOverAt >= start && x.HandedOverAt < end ? x.Amount : 0m),
                Accepted = g.Sum(x => x.AcceptedAt >= start && x.AcceptedAt < end ? x.Amount : 0m),
                OnHand = g.Sum(x => x.HandedOverAt == null || x.HandedOverAt >= end ? x.Amount : 0m),
                Awaiting = g.Sum(x => x.HandedOverAt < end && (x.AcceptedAt == null || x.AcceptedAt >= end) ? x.Amount : 0m)
            }).ToListAsync(ctx.RequestAborted);
        rows.RemoveAll(x => x.Collected + x.HandedOver + x.Accepted + x.OnHand + x.Awaiting == 0);
        var ids = rows.Select(x => x.Id).ToArray();
        var names = await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FullName, ctx.RequestAborted);
        return rows.Select(x => new RepresentativeRow(x.Id, names[x.Id], x.Count, x.Collected, x.HandedOver, x.Accepted, x.OnHand, x.Awaiting))
            .OrderByDescending(x => x.Collected).ThenBy(x => x.Name).ToList();
    }
}
