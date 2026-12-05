using System.Text;
using System.Text.RegularExpressions;

namespace FaizaDistribution.Application.Analytics;

/// <summary>
/// The assistant answers only a fixed list of questions. The question text selects one read-only tool;
/// it is never executed, never turned into SQL and never given to the model as an instruction.
/// </summary>
public static partial class AssistantGuard
{
    public const int MaxQuestionLength = 500;
    public const int MaxFactLength = 160;

    public static readonly IReadOnlyDictionary<string, string> Intents = new Dictionary<string, string>
    {
        ["best_branch"] = "Какой филиал показывает лучшие результаты?",
        ["overdue_debts"] = "Какие задолженности просрочены?",
        ["expense_change"] = "Почему изменились расходы?",
        ["restock"] = "Какие товары необходимо пополнить?",
        ["delayed_deliveries"] = "Какие поставки задерживаются?",
        ["attention_operations"] = "Какие операции требуют внимания?",
        ["sales_change"] = "Как изменились продажи за выбранный период?",
        ["balance_change"] = "Почему изменился остаток денежных средств?",
        ["cash_gap"] = "Где ожидается кассовый разрыв?",
        ["expiring_lots"] = "Какие партии скоро просрочатся?",
        ["top_debtors"] = "Какие клиенты имеют наибольшую задолженность?",
        ["expected_payments"] = "Какие платежи ожидаются?",
        ["scenario_compare"] = "Как различаются сценарные прогнозы?",
        ["operational_risks"] = "Какие операционные риски обнаружены?",
    };

    private static readonly (string Intent, string[] Keys)[] Rules =
    [
        // Порядок важен при равенстве совпадений: более узкие намерения стоят выше общих.
        ("expiring_lots", ["парти", "годност", "скоро просроч", "истека", "мӯҳлати истифода"]),
        ("top_debtors", ["наибольш", "крупнейш", "больше всего", "бештарин"]),
        ("cash_gap", ["разрыв", "кассов", "нехватк", "норасоии"]),
        ("scenario_compare", ["сценар", "сенари"]),
        ("operational_risks", ["операционн", "операционные риск", "амалиётӣ"]),
        ("best_branch", ["филиал", "лучш", "филиалҳо", "беҳтар"]),
        ("overdue_debts", ["просроч", "задолжен", "долг", "қарз", "мӯҳлат"]),
        ("expected_payments", ["ожида", "предстоя", "календар", "интизор"]),
        ("expense_change", ["расход", "затрат", "хароҷот"]),
        ("restock", ["пополн", "дефицит", "закончат", "заказать товар", "товар", "мол"]),
        ("delayed_deliveries", ["постав", "доставк", "задерж", "рейс", "интиқол"]),
        ("attention_operations", ["внимани", "подозр", "аномал", "дублик", "необычн", "операци", "амалиёт", "риск", "хатар", "проверк"]),
        ("sales_change", ["продаж", "выручк", "доход", "фурӯш"]),
        ("balance_change", ["остат", "баланс", "уменьш", "увелич", "денежн", "бақия"]),
    ];

    /// <summary>Picks the intent with the most keyword hits; ties resolve by rule order. Null means the question is not supported.</summary>
    public static string? Classify(string? question)
    {
        if (string.IsNullOrWhiteSpace(question)) return null;
        var text = question.ToLowerInvariant();
        var best = Rules.Select((rule, index) => (rule.Intent, Hits: rule.Keys.Count(text.Contains), index))
            .Where(x => x.Hits > 0).OrderByDescending(x => x.Hits).ThenBy(x => x.index).FirstOrDefault();
        return best.Hits > 0 ? best.Intent : null;
    }

    /// <summary>Validates the raw question: length, no control characters.</summary>
    public static string Normalize(string? question)
    {
        var text = (question ?? "").Trim();
        if (text.Length == 0) throw new BusinessException("Введите вопрос.", 400);
        if (text.Length > MaxQuestionLength) throw new BusinessException($"Вопрос длиннее {MaxQuestionLength} символов.", 400);
        if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) throw new BusinessException("Вопрос содержит недопустимые символы.", 400);
        return text;
    }

    /// <summary>
    /// Text from the database (names, descriptions) is passed to the model as quoted data: control characters,
    /// markup and prompt delimiters are removed and length is limited.
    /// </summary>
    public static string Fact(string? value)
    {
        var builder = new StringBuilder();
        foreach (var c in value ?? "")
            if (!char.IsControl(c) && c is not ('<' or '>' or '`' or '{' or '}' or '[' or ']' or '|')) builder.Append(c);
        var text = Whitespace().Replace(builder.ToString(), " ").Trim();
        return text.Length > MaxFactLength ? text[..MaxFactLength] + "…" : text;
    }

    /// <summary>A generated answer is rejected when it looks like a secret, code, SQL or a command, or invents numbers absent from the facts.</summary>
    public static bool IsSafeAnswer(string answer, string factsJson)
    {
        if (string.IsNullOrWhiteSpace(answer) || answer.Length > 2000) return false;
        if (Forbidden().IsMatch(answer)) return false;
        var factNumbers = Numbers().Matches(factsJson).Select(m => Canonical(m.Value)).ToHashSet();
        return Numbers().Matches(answer).Select(m => Canonical(m.Value)).All(factNumbers.Contains);
    }

    private static string Canonical(string number)
    {
        var text = new string(number.Where(c => !char.IsWhiteSpace(c) && c is not (' ' or ' ')).ToArray()).Replace(",", ".");
        return text.Contains('.') ? text.TrimEnd('0').TrimEnd('.') : text;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex(@"(?i)(password|пароль\s*[:=]|jwt|bearer\s|eyJ[a-z0-9_-]{10,}|connectionstring|host=|select\s.+\sfrom|insert\s+into|update\s+\S+\s+set|delete\s+from|drop\s+(table|schema)|```|<script|rm\s+-rf|powershell|cmd\.exe|/bin/sh|api[_-]?key|secret)")]
    private static partial Regex Forbidden();
    [GeneratedRegex(@"\d[\d   ]*(?:[.,]\d+)?")] private static partial Regex Numbers();
}
