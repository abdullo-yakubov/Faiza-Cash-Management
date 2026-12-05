namespace FaizaDistribution.Application;

public sealed record ProductPriceInput(long PriceListId, long ProductId, decimal Price, DateOnly ValidFrom);
