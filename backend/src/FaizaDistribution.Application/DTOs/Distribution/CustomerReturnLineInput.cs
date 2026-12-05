namespace FaizaDistribution.Application;

/// <summary>Строка возврата: строка отгрузки, количество, ячейка приёмки и состояние (available, quarantine, blocked).</summary>
public sealed record CustomerReturnLineInput(long ShipmentLineId, decimal Quantity, long LocationId, string? State);
