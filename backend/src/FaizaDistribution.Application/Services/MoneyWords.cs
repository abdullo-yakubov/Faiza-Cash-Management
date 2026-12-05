namespace FaizaDistribution.Application;

/// <summary>Сумма прописью на русском языке: сомони и дирамы.</summary>
public static class MoneyWords
{
    private static readonly string[] Units = ["", "один", "два", "три", "четыре", "пять", "шесть", "семь", "восемь", "девять", "десять", "одиннадцать", "двенадцать", "тринадцать", "четырнадцать", "пятнадцать", "шестнадцать", "семнадцать", "восемнадцать", "девятнадцать"];
    private static readonly string[] Tens = ["", "", "двадцать", "тридцать", "сорок", "пятьдесят", "шестьдесят", "семьдесят", "восемьдесят", "девяносто"];
    private static readonly string[] Hundreds = ["", "сто", "двести", "триста", "четыреста", "пятьсот", "шестьсот", "семьсот", "восемьсот", "девятьсот"];
    private static readonly (string One, string Few, string Many, bool Feminine)[] Scales =
        [("", "", "", false), ("тысяча", "тысячи", "тысяч", true), ("миллион", "миллиона", "миллионов", false), ("миллиард", "миллиарда", "миллиардов", false), ("триллион", "триллиона", "триллионов", false), ("квадриллион", "квадриллиона", "квадриллионов", false)];

    public static string Somoni(decimal amount)
    {
        if (amount < 0 || decimal.Round(amount, 2) != amount || amount > 9999999999999999.99m) throw new ArgumentOutOfRangeException(nameof(amount));
        var whole = (long)decimal.Truncate(amount);
        var dirams = (int)((amount - whole) * 100);
        var words = Number(whole);
        return $"{char.ToUpperInvariant(words[0])}{words[1..]} сомони {dirams:00} {Plural(dirams, "дирам", "дирама", "дирамов")}";
    }

    private static string Number(long value)
    {
        if (value == 0) return "ноль";
        var parts = new List<string>();
        for (var scale = 0; value > 0; scale++, value /= 1000)
        {
            var group = (int)(value % 1000);
            if (group == 0) continue;
            var words = new List<string> { Hundreds[group / 100] };
            var rest = group % 100;
            if (rest >= 20) { words.Add(Tens[rest / 10]); rest %= 10; }
            words.Add(Scales[scale].Feminine && (rest is 1 or 2) ? (rest == 1 ? "одна" : "две") : Units[rest]);
            if (scale > 0) words.Add(Plural(group, Scales[scale].One, Scales[scale].Few, Scales[scale].Many));
            parts.Insert(0, string.Join(' ', words.Where(x => x.Length > 0)));
        }
        return string.Join(' ', parts);
    }

    private static string Plural(int value, string one, string few, string many) =>
        value % 100 is >= 11 and <= 14 ? many : (value % 10) switch { 1 => one, >= 2 and <= 4 => few, _ => many };
}
