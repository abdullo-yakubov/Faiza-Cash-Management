using System.Globalization;
using System.Text;

namespace FaizaDistribution.Api;

public static class Csv
{
    public static string Money(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Текстовые ячейки экранируются от формул, суммы передаются как decimal.</summary>
    public static IResult File(string name, IEnumerable<string> headers, IEnumerable<object?[]> rows)
    {
        var text = new StringBuilder(string.Join(';', headers)).Append("\r\n");
        foreach (var row in rows)
            text.Append(string.Join(';', row.Select(x => x switch { decimal d => Money(d), long or int => x.ToString(), DateOnly d => ReportEndpoints.Cell(d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)), _ => ReportEndpoints.Cell(x?.ToString()) }))).Append("\r\n");
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray(), "text/csv; charset=utf-8", name);
    }
}
