namespace FaizaDistribution.Application;

/// <summary>Расход автопарка; оплата — ссылка на проведённый РКО или банковский платёж.</summary>
public sealed record VehicleExpenseInput(long VehicleId, long? TripId, string Kind, string? Status, DateOnly Date, decimal Amount, decimal? Liters, int? Odometer, string Description, long? OperationId, long? BankTransactionId, Guid RequestKey);
