namespace FaizaDistribution.Application;

/// <summary>Возврат клиента по отгрузке; FromRoute — товар не принят и возвращён с маршрута.</summary>
public sealed record CustomerReturnInput(Guid RequestKey, DateOnly Date, string? Reason, bool FromRoute, List<CustomerReturnLineInput> Lines);
