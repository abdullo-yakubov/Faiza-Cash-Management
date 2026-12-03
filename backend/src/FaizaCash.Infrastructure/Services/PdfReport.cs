using FaizaCash.Application;
using static FaizaCash.Application.Texts;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Globalization;
namespace FaizaCash.Infrastructure;
public sealed class PdfReport : IPdfReport
{
    public byte[] GenerateVoucher(string organization,string currency,bool income,bool posted,string number,DateOnly date,string cashbox,string cashboxCode,string category,string? counterparty,string description,decimal amount)
    {
        QuestPDF.Settings.License=LicenseType.Community;
        QuestPDF.Settings.UseEnvironmentFonts=false;
        string Money(decimal value)=>value.ToString("N2",CultureInfo.GetCultureInfo("ru-RU"))+" "+currency;
        var title=income?T("ПРИХОДНЫЙ КАССОВЫЙ ОРДЕР"):T("РАСХОДНЫЙ КАССОВЫЙ ОРДЕР");
        return Document.Create(document=>document.Page(page=>
        {
            page.Size(PageSizes.A4);page.Margin(42);page.DefaultTextStyle(style=>style.FontSize(11));
            page.Header().Column(column=>
            {
                column.Item().AlignCenter().Text(organization).Bold().FontColor("#1C5743").FontSize(15);
                column.Item().PaddingTop(20).AlignCenter().Text(title).Bold().FontSize(19);
                column.Item().PaddingTop(8).AlignCenter().Text(posted?T("ПРОВЕДЁН"):T("ЧЕРНОВИК")).FontColor(posted?"#1C5743":"#8A5A00").Bold();
            });
            page.Content().PaddingVertical(24).Column(column=>
            {
                column.Item().Row(row=>
                {
                    row.RelativeItem().Text(T("Документ № ")+number).Bold();
                    row.ConstantItem(150).AlignRight().Text(date.ToString("dd.MM.yyyy",CultureInfo.GetCultureInfo("ru-RU")));
                });
                column.Item().PaddingTop(16).Border(1).BorderColor("#C9D8D0").Padding(16).Column(details=>
                {
                    details.Item().Text(T("Касса: ")+cashbox+" ("+cashboxCode+")");
                    details.Item().PaddingTop(10).Text(T("Контрагент: ")+(string.IsNullOrWhiteSpace(counterparty)?"—":counterparty));
                    details.Item().PaddingTop(10).Text(T("Категория: ")+category);
                    details.Item().PaddingTop(10).Text(T("Основание: ")+description);
                });
                column.Item().PaddingTop(22).Text(T("Сумма: ")+Money(amount)).Bold().FontSize(16);
                column.Item().PaddingTop(10).Text(T("Сумма прописью: ")+MoneyWords.Somoni(amount));
                column.Item().PaddingTop(54).Row(row=>
                {
                    row.RelativeItem().Column(signature=>{signature.Item().Text(income?T("Принято от"):T("Выдано"));signature.Item().PaddingTop(26).Text("____________________________");});
                    row.RelativeItem().Column(signature=>{signature.Item().Text(T("Ответственный сотрудник"));signature.Item().PaddingTop(26).Text("____________________________");});
                });
                column.Item().PaddingTop(30).Text(T("Учебное представление. Не является утверждённой бухгалтерской формой.")).FontColor(Colors.Grey.Darken1).FontSize(8);
            });
            page.Footer().AlignRight().Text(t=>{t.Span(T("Faiza Cash · Страница "));t.CurrentPageNumber();t.Span(" / ");t.TotalPages();});
        })).GeneratePdf();
    }

    public byte[] GenerateTable(string organization,string title,string subtitle,IReadOnlyList<string> headers,IReadOnlyList<IReadOnlyList<string>> rows)
    {
        QuestPDF.Settings.License=LicenseType.Community;
        QuestPDF.Settings.UseEnvironmentFonts=false;
        return Document.Create(document=>document.Page(page=>
        {
            page.Size(PageSizes.A4.Landscape());page.Margin(28);page.DefaultTextStyle(s=>s.FontSize(8));
            page.Header().Column(c=>{c.Item().Text("FAIZA CASH / "+organization).FontColor("#1C5743").Bold().FontSize(12);c.Item().PaddingTop(10).Text(title).FontSize(18).Bold();c.Item().PaddingTop(4).Text(subtitle).FontColor(Colors.Grey.Darken1);});
            page.Content().PaddingVertical(14).Table(t=>
            {
                t.ColumnsDefinition(cols=>{for(var i=0;i<headers.Count;i++)cols.RelativeColumn();});
                t.Header(h=>{foreach(var name in headers)h.Cell().Background("#EAF4ED").Padding(4).Text(name).Bold();});
                foreach(var row in rows)foreach(var value in row)t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(4).Text(value);
            });
            page.Footer().AlignRight().Text(t=>{t.Span(T("Faiza Cash · Страница "));t.CurrentPageNumber();t.Span(" / ");t.TotalPages();});
        })).GeneratePdf();
    }

    public byte[] Generate(string organization,string currency,string title,string subtitle,IReadOnlyList<ReportLine> lines,decimal opening=0,bool balances=true)
    {
        // Academic diploma use. Reassess QuestPDF license before commercial use.
        QuestPDF.Settings.License=LicenseType.Community;
        QuestPDF.Settings.UseEnvironmentFonts=false;
        string Money(decimal v)=>v.ToString("N2",CultureInfo.GetCultureInfo("ru-RU"))+" "+currency;
        return Document.Create(document=>document.Page(page=>
        {
            page.Size(balances?PageSizes.A4.Landscape():PageSizes.A4);page.Margin(28);page.DefaultTextStyle(s=>s.FontSize(9));
            page.Header().Column(c=>{c.Item().Text("FAIZA CASH / "+organization).FontColor("#1C5743").Bold().FontSize(12);c.Item().PaddingTop(12).Text(title).FontSize(20).Bold();c.Item().PaddingTop(6).Text(subtitle).FontColor(Colors.Grey.Darken1);});
            page.Content().PaddingVertical(18).Column(c=>
            {
                if(balances)c.Item().Text(T("Остаток на начало: ")+Money(opening));
                c.Item().PaddingTop(12).Table(t=>
                {
                    t.ColumnsDefinition(cols=>{cols.ConstantColumn(62);cols.RelativeColumn(1.3f);cols.RelativeColumn(2);cols.RelativeColumn(1.2f);cols.ConstantColumn(74);cols.ConstantColumn(74);if(balances)cols.ConstantColumn(78);});
                    t.Header(h=>{foreach(var name in (balances?new[]{T("Дата"),T("Документ"),T("Основание"),T("Контрагент"),T("Приход"),T("Расход"),T("Остаток")}:new[]{T("Дата"),T("Документ"),T("Основание"),T("Контрагент"),T("Приход"),T("Расход")}))h.Cell().Background("#EAF4ED").Padding(5).Text(name).Bold();});
                    foreach(var row in lines)
                    {
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Date.ToString("dd.MM.yyyy"));
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Number+(row.Status=="draft"?T(" · Черновик"):""));
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Description);
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Counterparty??"—");
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Type=="income"?Money(row.Amount):"—");
                        t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Type=="expense"?Money(row.Amount):"—");
                        if(balances)t.Cell().BorderBottom(1).BorderColor("#E9EEEB").Padding(6).Text(row.Balance.HasValue?Money(row.Balance.Value):"—");
                    }
                });
                var income=lines.Where(x=>x.Type=="income").Sum(x=>x.Amount);var expense=lines.Where(x=>x.Type=="expense").Sum(x=>x.Amount);
                c.Item().PaddingTop(16).Text(T("Приход: ")+Money(income)+T("   Расход: ")+Money(expense)).Bold();
                if(balances)c.Item().PaddingTop(8).Text(T("Остаток на конец: ")+Money(opening+lines.Where(x=>x.Type=="opening").Sum(x=>x.Amount)+income-expense)).Bold().FontSize(12);
                c.Item().PaddingTop(24).Text(T("Учебное представление. Не является официальной бухгалтерской формой.")).FontColor(Colors.Grey.Darken1).FontSize(8);
            });
            page.Footer().AlignRight().Text(t=>{t.Span(T("Faiza Cash · Страница "));t.CurrentPageNumber();t.Span(" / ");t.TotalPages();});
        })).GeneratePdf();
    }
}
