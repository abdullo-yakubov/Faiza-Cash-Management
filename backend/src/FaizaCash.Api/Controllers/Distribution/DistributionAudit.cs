namespace FaizaCash.Api;

public static partial class DistributionApi
{
    /// <summary>Читаемые названия бизнес-событий модуля для журнала аудита.</summary>
    internal static readonly Dictionary<string, string> AuditActions = new()
    {
        ["dist_manufacturer_saved"] = "Сохранён производитель", ["dist_brand_saved"] = "Сохранён бренд", ["dist_category_saved"] = "Сохранена товарная категория",
        ["dist_product_saved"] = "Сохранён товар", ["dist_package_added"] = "Добавлена упаковка товара", ["dist_price_list_saved"] = "Сохранён прайс-лист",
        ["dist_price_set"] = "Установлена цена товара", ["dist_partner_saved"] = "Сохранён профиль партнёра", ["dist_warehouse_saved"] = "Сохранён склад",
        ["dist_zone_saved"] = "Сохранена складская зона", ["dist_location_saved"] = "Сохранена ячейка склада",
        ["stock_document_created"] = "Создан складской документ", ["stock_document_posted"] = "Проведён складской документ",
        ["stock_transfer_received"] = "Принято перемещение", ["stock_document_reversed"] = "Сторнирован складской документ", ["stock_document_cancelled"] = "Отменён складской документ",
    };

    internal static readonly Dictionary<string, string> AuditEntities = new()
    {
        ["product"] = "Товар", ["Product"] = "Товар", ["ProductPackage"] = "Упаковка товара", ["ProductPrice"] = "Цена товара", ["price_list"] = "Прайс-лист", ["PriceList"] = "Прайс-лист",
        ["brand"] = "Бренд", ["Brand"] = "Бренд", ["manufacturer"] = "Производитель", ["Manufacturer"] = "Производитель", ["product_category"] = "Товарная категория", ["ProductCategory"] = "Товарная категория",
        ["counterparty"] = "Контрагент", ["PartnerProfile"] = "Профиль партнёра", ["warehouse"] = "Склад", ["Warehouse"] = "Склад", ["WarehouseZone"] = "Складская зона", ["StorageLocation"] = "Ячейка склада",
        ["StockLot"] = "Партия товара", ["StockMovement"] = "Складское движение", ["stock_document"] = "Складской документ", ["StockDocument"] = "Складской документ", ["StockDocumentLine"] = "Строка складского документа",
    };
}
