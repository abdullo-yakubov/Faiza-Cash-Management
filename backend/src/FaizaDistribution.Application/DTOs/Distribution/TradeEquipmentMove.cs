namespace FaizaDistribution.Application;

/// <summary>Смена состояния оборудования: action = install | return | repair | write_off.</summary>
public sealed record TradeEquipmentMove(string Action, int Version, long? CustomerId, DateOnly? Date, string? Reason);
