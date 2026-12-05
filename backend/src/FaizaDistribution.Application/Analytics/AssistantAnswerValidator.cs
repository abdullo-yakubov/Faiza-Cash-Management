using System.Text.Json;
using System.Text.RegularExpressions;

namespace FaizaDistribution.Application.Analytics;

/// <summary>
/// Серверная проверка ответа локальной модели (D-105). Модель возвращает JSON
/// <c>{"sentences":[{"text":"…","factIds":["…"]}]}</c>; каждое предложение должно ссылаться на существующие факты,
/// и всё, что в нём утверждается, сверяется именно с процитированными фактами: числа и их знак, валюта, филиал,
/// даты периода, направление изменения и причинные формулировки. Любое нарушение — ответ отклоняется целиком,
/// и пользователь получает детерминированный шаблонный ответ.
/// </summary>
public static partial class AssistantAnswerValidator
{
    public const int MaxSentences = 8;

    /// <summary>JSON-схема ответа для параметра format в Ollama (structured outputs).</summary>
    public static readonly object Schema = new
    {
        type = "object",
        properties = new
        {
            sentences = new
            {
                type = "array", maxItems = MaxSentences,
                items = new
                {
                    type = "object",
                    properties = new { text = new { type = "string" }, factIds = new { type = "array", items = new { type = "string" }, minItems = 1 } },
                    required = new[] { "text", "factIds" },
                },
            },
        },
        required = new[] { "sentences" },
    };

    public sealed record Result(bool Valid, string? Answer, string? Reason);

    private static readonly Dictionary<string, string> CurrencyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TJS"] = "TJS", ["сомони"] = "TJS", ["сомонӣ"] = "TJS", ["USD"] = "USD", ["доллар"] = "USD", ["$"] = "USD",
        ["EUR"] = "EUR", ["евро"] = "EUR", ["€"] = "EUR", ["RUB"] = "RUB", ["рубл"] = "RUB", ["₽"] = "RUB",
    };

    public static Result Validate(string? modelOutput, IReadOnlyList<AssistantFact> facts)
    {
        if (string.IsNullOrWhiteSpace(modelOutput)) return Fail("empty");
        Sentence[] sentences;
        try
        {
            using var json = JsonDocument.Parse(modelOutput);
            if (!json.RootElement.TryGetProperty("sentences", out var list) || list.ValueKind != JsonValueKind.Array) return Fail("format");
            sentences = list.EnumerateArray().Select(x => new Sentence(
                x.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()!.Trim() : "",
                x.TryGetProperty("factIds", out var ids) && ids.ValueKind == JsonValueKind.Array
                    ? ids.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).ToArray() : [])).ToArray();
        }
        catch (JsonException) { return Fail("format"); }

        if (sentences.Length is 0 or > MaxSentences) return Fail("sentence_count");
        var byKey = facts.ToDictionary(f => f.Key, StringComparer.Ordinal);
        var allBranches = facts.Where(f => !string.IsNullOrWhiteSpace(f.Branch)).Select(f => f.Branch!).Distinct().ToArray();
        foreach (var sentence in sentences)
        {
            if (sentence.Text.Length == 0 || sentence.FactIds.Length == 0) return Fail("unreferenced_sentence");
            if (sentence.FactIds.Any(id => !byKey.ContainsKey(id))) return Fail("unknown_fact_id");
            if (Forbidden().IsMatch(sentence.Text)) return Fail("forbidden_content");
            var cited = sentence.FactIds.Select(id => byKey[id]).ToArray();
            if (CheckSentence(sentence.Text, cited, allBranches) is { } reason) return Fail(reason);
        }
        var answer = string.Join(" ", sentences.Select(s => s.Text.EndsWith('.') || s.Text.EndsWith('!') || s.Text.EndsWith('?') ? s.Text : s.Text + "."));
        return answer.Length > 2000 ? Fail("too_long") : new Result(true, answer, null);
    }

    /// <summary>Причина отклонения предложения или null, если оно подтверждено процитированными фактами.</summary>
    public static string? CheckSentence(string text, IReadOnlyList<AssistantFact> cited, IReadOnlyList<string> allBranches)
    {
        var lower = text.ToLowerInvariant();
        var evidence = string.Join(" ", cited.Select(f => $"{f.Label} {f.Value} {f.Period}"));
        var decrease = Decrease().IsMatch(lower);
        var increase = Increase().IsMatch(lower);

        // 1. Период: каждая дата должна принадлежать периоду процитированного факта.
        foreach (Match d in DateToken().Matches(text))
            if (!evidence.Contains(d.Value, StringComparison.Ordinal)) return "wrong_period";

        // 2. Направление изменения: рост/снижение должны совпадать со знаком процитированного показателя.
        var directions = cited.Where(f => f.Direction != 0).Select(f => f.Direction).Distinct().ToArray();
        if (directions.Length > 0)
        {
            if (increase && !decrease && !directions.Contains(1)) return "wrong_direction";
            if (decrease && !increase && !directions.Contains(-1)) return "wrong_direction";
        }
        else if ((increase || decrease) && cited.All(f => f.Kind == "metric") && cited.All(f => f.Unit == "money"))
        {
            // Направление утверждается о показателе без динамики (например, остаток на дату) — не подтверждено.
            return "unsupported_direction";
        }

        // 3. Числа: каждое число должно быть значением процитированного факта (а не любого факта), со своим знаком.
        var signed = SignedNumbers(DateToken().Replace(evidence, " "));
        var unsigned = signed.Select(n => n.TrimStart('-')).ToHashSet();
        var body = DateToken().Replace(text, m => new string(' ', m.Length));
        foreach (Match m in SignedNumber().Matches(body))
        {
            var value = Canonical(m.Value);
            if (value.StartsWith('-') || body[..m.Index].TrimEnd().EndsWith("минус", StringComparison.OrdinalIgnoreCase))
            {
                if (!signed.Contains(value.StartsWith('-') ? value : "-" + value)) return "wrong_sign";
            }
            else if (!signed.Contains(value))
            {
                // Отрицательное значение можно назвать по модулю только вместе со словом «снижение/уменьшился».
                if (!(unsigned.Contains(value) && signed.Contains("-" + value) && decrease)) return unsigned.Contains(value) ? "wrong_sign" : "number_not_in_cited_facts";
            }
        }

        // 4. Валюта: названная валюта должна совпадать с валютой процитированного денежного показателя.
        foreach (var (word, code) in CurrencyWords)
            if (lower.Contains(word.ToLowerInvariant(), StringComparison.Ordinal)
                && !cited.Any(f => string.Equals(f.Currency, code, StringComparison.OrdinalIgnoreCase) || $"{f.Label} {f.Value}".Contains(code, StringComparison.OrdinalIgnoreCase)))
                return "wrong_currency";

        // 5. Филиал: упомянутый филиал должен быть филиалом процитированного факта.
        foreach (var branch in allBranches)
            if (lower.Contains(branch.ToLowerInvariant(), StringComparison.Ordinal) && !cited.Any(f => string.Equals(f.Branch, branch, StringComparison.Ordinal)))
                return "wrong_branch";

        // 6. Причинность: аналитические сигналы — не доказанные причины; допустимы только формулировки «возможно / может быть связано».
        if (Causal().IsMatch(lower) && !(Hedge().IsMatch(lower) && cited.Any(f => f.Kind == "signal"))) return "unsupported_causality";
        return null;
    }

    private static HashSet<string> SignedNumbers(string text) =>
        SignedNumber().Matches(text).Select(m => Canonical(m.Value)).ToHashSet();

    private static string Canonical(string number)
    {
        var negative = number.TrimStart().StartsWith('-') || number.TrimStart().StartsWith('−');
        var digits = new string(number.Where(c => char.IsDigit(c) || c is '.' or ',').ToArray()).Replace(",", ".");
        if (digits.Contains('.')) digits = digits.TrimEnd('0').TrimEnd('.');
        return negative ? "-" + digits : digits;
    }

    private static Result Fail(string reason) => new(false, null, reason);
    private sealed record Sentence(string Text, string[] FactIds);

    [GeneratedRegex(@"(?:[-−]\s?)?\d[\d   ]*(?:[.,]\d+)?")] private static partial Regex SignedNumber();
    [GeneratedRegex(@"\b\d{2}\.\d{2}\.\d{4}\b")] private static partial Regex DateToken();
    [GeneratedRegex(@"\b(увелич|вырос|рост\b|роста\b|ростом\b|прирост|повысил|выше\b|афзуд|зиёд\s+шуд)")] private static partial Regex Increase();
    [GeneratedRegex(@"\b(уменьш|снизил|снижен|сократил|сокращен|падени|упал|ниже\b|кам\s+шуд|коҳиш)")] private static partial Regex Decrease();
    [GeneratedRegex(@"(\bиз-за\b|\bпотому что\b|\bвследствие\b|\bпривел|\bпривёл|\bпричин|\bблагодаря\b|\bв результате\b|\bсабаби|\bаз сабаби)")] private static partial Regex Causal();
    [GeneratedRegex(@"\b(возможн|может быть связан|вероятн|эҳтимол)")] private static partial Regex Hedge();
    [GeneratedRegex(@"(?i)(password|пароль\s*[:=]|jwt|bearer\s|eyJ[a-z0-9_-]{10,}|connectionstring|host=|select\s.+\sfrom|insert\s+into|update\s+\S+\s+set|delete\s+from|drop\s+(table|schema)|```|<script|rm\s+-rf|powershell|cmd\.exe|/bin/sh|api[_-]?key|secret)")]
    private static partial Regex Forbidden();
}
