using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FaizaDistribution.Application;
using FaizaDistribution.Infrastructure;
using Xunit;

public class TextsTests
{
    [Fact]
    public void Every_pdf_and_report_text_has_tajik_translation()
    {
        var root = Path.GetFullPath(Path.Combine(Here(), "../../src"));
        var files = new[] { "FaizaDistribution.Infrastructure/Services/PdfReport.cs", "FaizaDistribution.Api/Controllers/ReportEndpoints.cs", "FaizaDistribution.Api/Controllers/RepresentativeReportEndpoints.cs", "FaizaDistribution.Api/Controllers/ShiftReportEndpoints.cs" };
        var keys = files.SelectMany(x => Regex.Matches(File.ReadAllText(Path.Combine(root, x)), "\\bT\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value)).Distinct().ToArray();
        Assert.True(keys.Length > 40);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Texts.Tajik;
            var same = new[] { "Касса: ", "Контрагент: ", "Категория: ", "Контрагент", "Касса", "Филиал" };
            Assert.DoesNotContain(keys, x => !same.Contains(x) && Texts.T(x) == x);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    private static string Here([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
