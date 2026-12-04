namespace FaizaDistribution.Application;

/// <summary>Смена состояния рейса: loading, in_progress, completed, cancelled; одометр — при выезде и возвращении.</summary>
public sealed record TripStatusInput(string Status, int? Odometer, string? Note);
