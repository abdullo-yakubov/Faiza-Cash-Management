namespace FaizaDistribution.Application.Analytics;

/// <summary>
/// Проверенный факт для ассистента (D-105). Числа вычисляет C#-код; модель может только сослаться на факт по <see cref="Key"/>.
/// </summary>
/// <param name="Key">Идентификатор факта (factId), на который ссылается ответ модели.</param>
/// <param name="Label">Название показателя.</param>
/// <param name="Value">Значение в отображаемом виде.</param>
/// <param name="Kind">metric — вычисленный показатель; signal — аналитический сигнал (не доказанная причина); period — период.</param>
/// <param name="Currency">Код валюты денежного показателя.</param>
/// <param name="Unit">money, count или text.</param>
/// <param name="Branch">Филиал, к которому относится показатель.</param>
/// <param name="Period">Период показателя (dd.MM.yyyy–dd.MM.yyyy).</param>
/// <param name="Direction">Направление изменения: 1 — рост, -1 — снижение, 0 — нет или неприменимо.</param>
public sealed record AssistantFact(string Key, string Label, string Value, string Kind = "metric", string? Currency = null, string Unit = "text",
    string? Branch = null, string? Period = null, int Direction = 0);
