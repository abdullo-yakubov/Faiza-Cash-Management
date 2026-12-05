using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FaizaDistribution.Application;

/// <summary>Разобранная строка банковской выписки.</summary>
public sealed record StatementRow(int LineNumber, DateOnly Date, string Type, decimal Amount, string Description, string? Reference, string? CounterpartyName);

/// <summary>Ошибка разбора строки выписки.</summary>
public sealed record StatementError(int LineNumber, string Message);

/// <summary>
/// Разбор выписки CSV/XLSX в единый формат. Первая строка — заголовок. Обязательные столбцы: дата и либо сумма
/// со знаком (плюс — поступление, минус — списание), либо пара «поступление/списание». Необязательные:
/// назначение, номер документа, контрагент. Даты dd.MM.yyyy или yyyy-MM-dd, десятичный разделитель — точка или запятая.
/// </summary>
public static class StatementParser
{
    public const int MaxLines = 5000;
    static readonly string[] DateNames = ["date", "дата", "сана"];
    static readonly string[] AmountNames = ["amount", "сумма", "маблағ"];
    static readonly string[] IncomeNames = ["income", "credit", "поступление", "кредит", "приход"];
    static readonly string[] ExpenseNames = ["expense", "debit", "списание", "дебет", "расход"];
    static readonly string[] DescriptionNames = ["description", "назначение", "назначение платежа", "описание", "purpose"];
    static readonly string[] ReferenceNames = ["reference", "номер", "номер документа", "документ", "ref"];
    static readonly string[] CounterpartyNames = ["counterparty", "контрагент", "плательщик/получатель", "payer"];

    /// <summary>CSV: разделитель «;» или «,» (определяется по заголовку), кавычки по RFC 4180.</summary>
    public static IReadOnlyList<string[]> SplitCsv(string text)
    {
        text = text.TrimStart('﻿');
        var firstLine = text.Split('\n', 2)[0];
        var separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Any(x => x.Trim().Length > 0)) rows.Add([.. row]);
                row.Clear();
            }
            else cell.Append(c);
        }
        row.Add(cell.ToString());
        if (row.Any(x => x.Trim().Length > 0)) rows.Add([.. row]);
        return rows;
    }

    public static (IReadOnlyList<StatementRow> Rows, IReadOnlyList<StatementError> Errors) Parse(IReadOnlyList<string[]> table)
    {
        var errors = new List<StatementError>();
        var rows = new List<StatementRow>();
        if (table.Count < 2) return (rows, [new StatementError(1, "Файл пустой или содержит только заголовок.")]);
        if (table.Count - 1 > MaxLines) return (rows, [new StatementError(1, $"В выписке больше {MaxLines} строк.")]);
        var header = table[0].Select(h => h.Trim().ToLowerInvariant()).ToArray();
        int Find(string[] names) => Array.FindIndex(header, h => names.Contains(h));
        var date = Find(DateNames); var amount = Find(AmountNames); var income = Find(IncomeNames); var expense = Find(ExpenseNames);
        var description = Find(DescriptionNames); var reference = Find(ReferenceNames); var counterparty = Find(CounterpartyNames);
        if (date < 0 || amount < 0 && (income < 0 || expense < 0))
            return (rows, [new StatementError(1, "В заголовке нужны столбцы «Дата» и «Сумма» (или «Поступление» и «Списание»).")]);
        for (var i = 1; i < table.Count; i++)
        {
            var line = i + 1;
            string Cell(int index) => index >= 0 && index < table[i].Length ? table[i][index].Trim() : "";
            if (!TryDate(Cell(date), out var day)) { errors.Add(new(line, "Некорректная дата.")); continue; }
            decimal value; string type;
            if (amount >= 0)
            {
                if (!TryAmount(Cell(amount), out value) || value == 0) { errors.Add(new(line, "Некорректная сумма.")); continue; }
                type = value > 0 ? "income" : "expense"; value = Math.Abs(value);
            }
            else
            {
                var hasIncome = TryAmount(Cell(income), out var inc) && inc != 0;
                var hasExpense = TryAmount(Cell(expense), out var exp) && exp != 0;
                if (hasIncome == hasExpense || inc < 0 || exp < 0) { errors.Add(new(line, "Укажите сумму либо в поступлении, либо в списании.")); continue; }
                (type, value) = hasIncome ? ("income", inc) : ("expense", exp);
            }
            if (!(value <= 9999999999999999.99m && decimal.Round(value, 2) == value)) { errors.Add(new(line, "Сумма должна иметь не больше двух знаков после запятой.")); continue; }
            var text = Clean(Cell(description), 500);
            rows.Add(new StatementRow(line, day, type, value, text, NullIfEmpty(Clean(Cell(reference), 120)), NullIfEmpty(Clean(Cell(counterparty), 200))));
        }
        return (rows, errors);
    }

    /// <summary>
    /// Хеш строки для проверки повторной загрузки: счёт, дата, направление, сумма, номер, назначение и порядковый номер
    /// одинаковой строки внутри файла (две одинаковые оплаты в один день — это две разные строки).
    /// </summary>
    public static IReadOnlyList<string> Hashes(long accountId, IReadOnlyList<StatementRow> rows)
    {
        var seen = new Dictionary<string, int>();
        var result = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            var key = string.Join('|', accountId.ToString(CultureInfo.InvariantCulture), row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), row.Type,
                row.Amount.ToString("0.00", CultureInfo.InvariantCulture), row.Reference ?? "", row.Description.ToUpperInvariant());
            var occurrence = seen[key] = seen.GetValueOrDefault(key) + 1;
            result.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key + "#" + occurrence))));
        }
        return result;
    }

    public static bool TryDate(string value, out DateOnly date)
    {
        if (DateOnly.TryParseExact(value, ["dd.MM.yyyy", "yyyy-MM-dd", "d.M.yyyy", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return true;
        // XLSX хранит даты числом (серийный номер дня); допустимы годы примерно 1955–2119.
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var serial) && serial is >= 20000 and <= 80000)
        {
            date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
            return true;
        }
        return false;
    }

    public static bool TryAmount(string value, out decimal amount)
    {
        var text = value.Replace(" ", "").Replace(" ", "").Replace(',', '.');
        if (text.Length == 0) { amount = 0; return false; }
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    static string Clean(string value, int max)
    {
        var text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return text.Length > max ? text[..max] : text;
    }

    static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
