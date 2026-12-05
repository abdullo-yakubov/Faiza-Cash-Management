namespace FaizaDistribution.Application;

/// <summary>Действие над заказом с проверкой версии (оптимистичная блокировка) и причиной для отмены и закрытия.</summary>
public sealed record SalesOrderActionInput(int ExpectedVersion, string? Reason);
