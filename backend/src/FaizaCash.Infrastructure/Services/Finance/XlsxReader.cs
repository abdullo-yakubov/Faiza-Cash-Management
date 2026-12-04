using System.Globalization;
using FaizaDistribution.Application;
using System.IO.Compression;
using System.Xml.Linq;

namespace FaizaDistribution.Infrastructure;

/// <summary>
/// Минимальное чтение первого листа XLSX (Office Open XML) без сторонних библиотек: общие строки, встроенные строки и числа.
/// Формулы не вычисляются (берётся сохранённое значение). Размер архива и число ячеек ограничены.
/// </summary>
public static class XlsxReader
{
    static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace PackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    const long MaxUncompressed = 20 * 1024 * 1024;

    public static bool LooksLikeXlsx(byte[] content) => content.Length > 4 && content[0] == 'P' && content[1] == 'K';

    public static IReadOnlyList<string[]> Read(byte[] content)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            if (zip.Entries.Sum(e => e.Length) > MaxUncompressed) throw new BusinessException("Файл XLSX слишком большой.", 413);
            XDocument Load(string path) => XDocument.Load((zip.GetEntry(path) ?? throw new BusinessException("Файл не похож на книгу XLSX.", 400)).Open());
            var shared = zip.GetEntry("xl/sharedStrings.xml") is null ? [] : Load("xl/sharedStrings.xml").Root!.Elements(Main + "si")
                .Select(si => string.Concat(si.Descendants(Main + "t").Select(t => t.Value))).ToArray();
            var workbook = Load("xl/workbook.xml");
            var relId = workbook.Root!.Element(Main + "sheets")?.Elements(Main + "sheet").FirstOrDefault()?.Attribute(Rel + "id")?.Value;
            var target = Load("xl/_rels/workbook.xml.rels").Root!.Elements(PackageRel + "Relationship").FirstOrDefault(r => r.Attribute("Id")?.Value == relId)?.Attribute("Target")?.Value
                ?? "worksheets/sheet1.xml";
            var sheetPath = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
            var rows = new List<string[]>();
            foreach (var row in Load(sheetPath).Descendants(Main + "row"))
            {
                var cells = new SortedDictionary<int, string>();
                foreach (var c in row.Elements(Main + "c"))
                {
                    var column = ColumnIndex(c.Attribute("r")?.Value) ?? (cells.Count == 0 ? 0 : cells.Keys.Max() + 1);
                    if (column > 100) continue;
                    var type = c.Attribute("t")?.Value;
                    var value = c.Element(Main + "v")?.Value ?? "";
                    cells[column] = type switch
                    {
                        "s" => int.TryParse(value, out var i) && i >= 0 && i < shared.Length ? shared[i] : "",
                        "inlineStr" => string.Concat(c.Descendants(Main + "t").Select(t => t.Value)),
                        _ => value
                    };
                }
                if (cells.Count == 0) continue;
                var array = new string[cells.Keys.Max() + 1];
                for (var i = 0; i < array.Length; i++) array[i] = cells.GetValueOrDefault(i, "");
                rows.Add(array);
                if (rows.Count > 5002) break;
            }
            return rows;
        }
        catch (InvalidDataException) { throw new BusinessException("Файл XLSX повреждён.", 400); }
        catch (System.Xml.XmlException) { throw new BusinessException("Файл XLSX повреждён.", 400); }
    }

    static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return null;
        var index = 0;
        foreach (var ch in reference.TakeWhile(char.IsLetter)) index = index * 26 + (char.ToUpper(ch, CultureInfo.InvariantCulture) - 'A' + 1);
        return index == 0 ? null : index - 1;
    }
}
