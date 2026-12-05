namespace FaizaDistribution.Application;

/// <summary>
/// Правила валютной конвертации V10. Курс задаётся явно (единиц валюты получателя за единицу валюты отправителя,
/// до 6 знаков), сумма зачисления = round(сумма × курс, 2, от нуля). Пересчёт «один к одному» между разными
/// валютами не допускается: такой перевод требует курса и суммы зачисления, которые проверяются друг против друга.
/// </summary>
public static class CurrencyRules
{
    public const decimal MaxRate = 1_000_000m;

    public static decimal Convert(decimal amount, decimal rate) => decimal.Round(amount * rate, 2, MidpointRounding.AwayFromZero);

    public static bool ValidRate(decimal? rate) => rate is > 0 and <= MaxRate && decimal.Round(rate.Value, 6) == rate.Value;

    /// <summary>
    /// Сумма зачисления перевода или текст ошибки. Для одной валюты курс не нужен, а сумма зачисления (если указана)
    /// должна совпасть с суммой списания. Для разных валют обязательны курс и сумма, совпадающая с пересчётом.
    /// </summary>
    public static (decimal? Target, string? Error) TargetAmount(bool sameCurrency, decimal amount, decimal? targetAmount, decimal? rate)
    {
        if (sameCurrency)
        {
            if (rate.HasValue && rate.Value != 1m) return (null, "Для счетов в одной валюте курс не указывается.");
            if (targetAmount.HasValue && targetAmount.Value != amount) return (null, "Для счетов в одной валюте сумма зачисления равна сумме списания.");
            return (amount, null);
        }
        if (!ValidRate(rate)) return (null, "Для перевода между валютами укажите курс (больше нуля, до 6 знаков после запятой).");
        var expected = Convert(amount, rate!.Value);
        if (expected <= 0) return (null, "Сумма зачисления после пересчёта равна нулю.");
        if (targetAmount.HasValue && targetAmount.Value != expected)
            return (null, $"Сумма зачисления не совпадает с пересчётом по курсу: ожидается {expected:0.00}.");
        return (expected, null);
    }
}
