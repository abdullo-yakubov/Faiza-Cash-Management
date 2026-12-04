namespace FaizaDistribution.Application;

/// <summary>Количество к отгрузке по строке заказа (из её резерва).</summary>
public sealed record ShipmentLineInput(long SalesOrderLineId, decimal Quantity);
