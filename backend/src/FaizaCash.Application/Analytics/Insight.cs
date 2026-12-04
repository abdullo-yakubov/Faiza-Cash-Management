namespace FaizaDistribution.Application.Analytics;

/// <summary>
/// One analytics result with its evidence. <c>Kind</c> is "insight" (statistics on posted data) or "forecast".
/// <c>Algorithm</c> names the exact method so that a statistical rule is never presented as a trained model.
/// A signal is a reason to check documents, not evidence of an offence.
/// </summary>
public sealed record Insight(
    string Kind,
    string Code,
    string Severity,
    string Title,
    string Explanation,
    string Algorithm,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<InsightSource> Sources,
    object? Data = null);

/// <summary>Reference to the data an insight was computed from: an entity with its id, or a metric with its value.</summary>
public sealed record InsightSource(string Type, string Id, string Label, string? Value = null);

/// <summary>Who is asking: computed on the server from the user's roles and assigned cashboxes, never from the request.</summary>
public sealed record AnalyticsScope(Guid UserId, long[] Cashboxes, long[]? Branches, bool CanViewDebts, bool IsAdmin, IReadOnlyCollection<string> Roles);

public static class Disclaimers
{
    public const string NotEvidence = "Статистический сигнал не является доказательством нарушения. Проверьте первичные документы.";
    public const string Forecast = "Прогноз — оценка по истории, а не обязательство. Решения принимает ответственный сотрудник.";
}
