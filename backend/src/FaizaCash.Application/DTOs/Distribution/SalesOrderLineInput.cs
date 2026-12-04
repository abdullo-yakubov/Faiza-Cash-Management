namespace FaizaDistribution.Application;

/// <summary>Строка заказа клиента в базовых единицах; скидка в процентах от 0 до 100.</summary>
public sealed record SalesOrderLineInput(long ProductId, decimal Quantity, decimal? UnitPrice, decimal DiscountPercent);
