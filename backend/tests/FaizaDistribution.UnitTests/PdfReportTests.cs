using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Xunit;

namespace FaizaDistribution.UnitTests;

/// <summary>
/// Печатные формы должны собираться без ошибок вёрстки QuestPDF при длинном названии организации и брендированной шапке.
/// Регрессия V10: фирменная шапка ломала ПКО/РКО и кассовую книгу (DocumentLayoutException → HTTP 500).
/// </summary>
public class PdfReportTests
{
    const string Organization = "Общество с ограниченной ответственностью «Фаиза» — дистрибуция продуктов питания, Душанбе";
    static readonly PdfReport Pdf = new();

    static void AssertPdf(byte[] bytes)
    {
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Voucher_is_generated(bool income, bool posted) =>
        AssertPdf(Pdf.GenerateVoucher(Organization, "TJS", income, posted, "ПКО-MAIN-2026-000001", new DateOnly(2026, 12, 4),
            "Основная касса центрального офиса", "MAIN", "Оплата покупателя", "ООО «Покупатель»", new string('Д', 900), 1234567.89m));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cashbook_is_generated(bool balances)
    {
        var lines = Enumerable.Range(1, 120).Select(i => new ReportLine($"РКО-{i:D6}", new DateOnly(2026, 12, 1).AddDays(i % 3), "Строка кассовой книги " + i,
            i % 2 == 0 ? "income" : "expense", 100m + i, "Контрагент " + i, 1000m + i)).ToList();
        AssertPdf(Pdf.Generate(Organization, "TJS", "Кассовая книга", "01.12.2026 — 04.12.2026", lines, 5000m, balances));
    }

    [Fact]
    public void Table_is_generated() =>
        AssertPdf(Pdf.GenerateTable(Organization, "Отчёт", "Период", ["Дата", "Номер", "Сумма"],
            Enumerable.Range(1, 50).Select(i => (IReadOnlyList<string>)[$"0{i % 9 + 1}.12.2026", "N" + i, (i * 10).ToString()]).ToList()));
}
