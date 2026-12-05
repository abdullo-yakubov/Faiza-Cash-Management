namespace FaizaDistribution.Application;

/// <summary>Заказ клиента: цена строки берётся из прайс-листа на дату заказа, если строка не задаёт цену явно.</summary>
public sealed record SalesOrderInput(long CustomerId, long WarehouseId, long? PriceListId, Guid? RepresentativeId, DateOnly OrderDate, DateOnly? DeliveryDate, string? Note, List<SalesOrderLineInput> Lines, Guid RequestKey, string? SalesMode = null);
