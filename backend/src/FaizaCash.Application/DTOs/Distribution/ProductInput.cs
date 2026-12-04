namespace FaizaDistribution.Application;

public sealed record ProductInput(string Sku, string Name, string? Barcode, long? BrandId, long? ManufacturerId, long? CategoryId, string BaseUnit, string StorageCondition, int? ShelfLifeDays, decimal MinStock, decimal WeightKg, bool TrackLots, string? ImageUrl, string? ImageSource, bool? Active);
