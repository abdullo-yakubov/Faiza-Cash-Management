namespace FaizaDistribution.Application;

/// <summary>Рейс доставки.</summary>
public sealed record DeliveryTripInput(DateOnly Date, long VehicleId, long DriverId, string? Route, string? Note, Guid RequestKey);
