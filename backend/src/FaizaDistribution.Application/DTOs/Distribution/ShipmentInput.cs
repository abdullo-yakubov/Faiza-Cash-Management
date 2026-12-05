namespace FaizaDistribution.Application;

/// <summary>Отгрузка: без строк — всё зарезервированное; со строками — частичная отгрузка указанных количеств.</summary>
public sealed record ShipmentInput(Guid RequestKey, DateOnly Date, List<ShipmentLineInput>? Lines);
