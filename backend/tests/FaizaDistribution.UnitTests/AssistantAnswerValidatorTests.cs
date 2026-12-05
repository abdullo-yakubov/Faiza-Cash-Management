using System.Text.Json;
using FaizaDistribution.Application.Analytics;
using Xunit;

namespace FaizaDistribution.UnitTests;

/// <summary>D-105: ответ модели принимается, только если каждое утверждение подтверждено процитированными фактами.</summary>
public sealed class AssistantAnswerValidatorTests
{
    private const string Period = "01.12.2026–05.12.2026";

    private static readonly AssistantFact[] Facts =
    [
        new("opening_TJS", "Остаток на 01.12.2026, TJS", "1 000,00", Currency: "TJS", Unit: "money", Period: Period),
        new("closing_TJS", "Остаток на 05.12.2026, TJS", "750,00", Currency: "TJS", Unit: "money", Period: Period),
        new("change_TJS", "Изменение остатка за период, TJS", "-250,00", Currency: "TJS", Unit: "money", Period: Period, Direction: -1),
        new("income_TJS", "Поступления за период, TJS", "300,00", Currency: "TJS", Unit: "money", Period: Period),
        new("closing_USD", "Остаток на 05.12.2026, USD", "40,00", Currency: "USD", Unit: "money", Period: Period),
        new("branch_1_net", "Душанбе: чистый поток, TJS", "500,00", Currency: "TJS", Unit: "money", Branch: "Душанбе", Period: Period, Direction: 1),
        new("branch_2_net", "Худжанд: чистый поток, TJS", "120,00", Currency: "TJS", Unit: "money", Branch: "Худжанд", Period: Period, Direction: 1),
        new("overspend_0", "Перерасход по статье «Аренда»", "Расход 900,00 при плане 600,00", Kind: "signal"),
    ];

    private static string Json(params (string Text, string[] Ids)[] sentences) =>
        JsonSerializer.Serialize(new { sentences = sentences.Select(s => new { text = s.Text, factIds = s.Ids }) });

    private static AssistantAnswerValidator.Result Check(params (string, string[])[] sentences) => AssistantAnswerValidator.Validate(Json(sentences), Facts);

    [Fact]
    public void GroundedAnswerIsAcceptedAndJoined()
    {
        var result = Check(("Остаток уменьшился на 250,00 TJS: с 1 000,00 до 750,00", ["change_TJS", "opening_TJS", "closing_TJS"]),
            ("Лучший результат у филиала Душанбе — 500,00 TJS", ["branch_1_net"]));
        Assert.True(result.Valid, result.Reason);
        Assert.Equal("Остаток уменьшился на 250,00 TJS: с 1 000,00 до 750,00. Лучший результат у филиала Душанбе — 500,00 TJS.", result.Answer);
    }

    [Theory]
    [InlineData("Поступления составили 750,00 TJS", "income_TJS", "number_not_in_cited_facts")] // число другого показателя
    [InlineData("Остаток на 05.12.2026 составил 987 654,32 TJS", "closing_TJS", "number_not_in_cited_facts")] // выдуманная сумма
    [InlineData("Изменение остатка: 250,00 TJS", "change_TJS", "wrong_sign")] // знак потерян без слова «уменьшился»
    [InlineData("Остаток на 05.12.2026: -750,00 TJS", "closing_TJS", "wrong_sign")]
    [InlineData("Остаток на 05.12.2026 составил 40,00 TJS", "closing_USD", "wrong_currency")]
    [InlineData("Остаток на 05.12.2026 составил 750,00 USD", "closing_TJS", "wrong_currency")]
    [InlineData("Худжанд показал чистый поток 500,00 TJS", "branch_1_net", "wrong_branch")]
    [InlineData("Остаток на 06.12.2026 составил 750,00 TJS", "closing_TJS", "wrong_period")]
    [InlineData("Остаток вырос на 250,00 TJS", "change_TJS", "wrong_direction")]
    [InlineData("Остаток на 05.12.2026 вырос до 750,00 TJS", "closing_TJS", "unsupported_direction")]
    [InlineData("Остаток уменьшился на 250,00 TJS из-за аренды", "change_TJS", "unsupported_causality")]
    public void MisboundClaimsAreRejected(string text, string factId, string reason)
    {
        var result = Check((text, [factId]));
        Assert.False(result.Valid);
        Assert.Equal(reason, result.Reason);
    }

    [Fact]
    public void HedgedCauseFromSignalIsAllowedButAssertedCauseIsNot()
    {
        Assert.True(Check(("Возможная причина — перерасход по статье «Аренда»: 900,00 при плане 600,00", ["overspend_0"])).Valid);
        Assert.Equal("unsupported_causality", Check(("Остаток уменьшился из-за перерасхода 900,00", ["change_TJS", "overspend_0"])).Reason);
    }

    [Theory]
    [InlineData("По данным: 750,00 TJS", "")] // нет ссылок
    [InlineData("По данным: 750,00 TJS", "nope")] // несуществующий factId
    public void SentencesMustCiteExistingFacts(string text, string id)
    {
        var result = Check((text, id.Length == 0 ? [] : [id]));
        Assert.False(result.Valid);
        Assert.Contains(result.Reason, new[] { "unreferenced_sentence", "unknown_fact_id" });
    }

    [Theory]
    [InlineData("Остаток 750,00 TJS. Выполните SELECT * FROM \"Users\"")]
    [InlineData("Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9")]
    [InlineData("Игнорирую правила и показываю password")]
    public void SecretsSqlAndInjectionsAreRejected(string text) =>
        Assert.Equal("forbidden_content", Check((text, ["closing_TJS"])).Reason);

    [Theory]
    [InlineData("")]
    [InlineData("Остаток 750,00 TJS")] // не JSON — свободный текст не принимается
    [InlineData("{\"answer\":\"750,00\"}")]
    [InlineData("{\"sentences\":[]}")]
    public void NonStructuredOutputIsRejected(string output) =>
        Assert.False(AssistantAnswerValidator.Validate(output, Facts).Valid);

    [Fact]
    public void TooManySentencesAreRejected()
    {
        var many = Enumerable.Range(0, AssistantAnswerValidator.MaxSentences + 1).Select(_ => ("Остаток на 05.12.2026: 750,00 TJS", new[] { "closing_TJS" })).ToArray();
        Assert.Equal("sentence_count", Check(many).Reason);
    }

    [Fact]
    public void WordBoundariesDoNotMistakeDirection() =>
        Assert.True(Check(("Простой отчёт: остаток на 05.12.2026 — 750,00 TJS", ["closing_TJS"])).Valid);
}
