namespace FaizaDistribution.Api;

public static partial class DistributionApi
{
    /// <summary>Читаемые названия бизнес-событий модуля для журнала аудита.</summary>
    internal static readonly Dictionary<string, string> AuditActions = new()
    {
        ["dist_equipment_created"] = "Добавлено торговое оборудование", ["dist_equipment_install"] = "Оборудование установлено у клиента",
        ["dist_equipment_return"] = "Оборудование возвращено на склад", ["dist_equipment_repair"] = "Оборудование передано в ремонт", ["dist_equipment_write_off"] = "Оборудование списано",
        ["dist_manufacturer_saved"] = "Сохранён производитель", ["dist_brand_saved"] = "Сохранён бренд", ["dist_category_saved"] = "Сохранена товарная категория",
        ["dist_product_saved"] = "Сохранён товар", ["dist_package_added"] = "Добавлена упаковка товара", ["dist_price_list_saved"] = "Сохранён прайс-лист",
        ["dist_price_set"] = "Установлена цена товара", ["dist_partner_saved"] = "Сохранён профиль партнёра", ["dist_warehouse_saved"] = "Сохранён склад",
        ["dist_zone_saved"] = "Сохранена складская зона", ["dist_location_saved"] = "Сохранена ячейка склада",
        ["stock_document_created"] = "Создан складской документ", ["stock_document_posted"] = "Проведён складской документ",
        ["stock_transfer_received"] = "Принято перемещение", ["stock_document_reversed"] = "Сторнирован складской документ", ["stock_document_cancelled"] = "Отменён складской документ",
        // V10 Agent 02: закупки, продажи, логистика, маркетинг.
        ["purchase_order_created"] = "Создан заказ поставщику", ["purchase_order_ordered"] = "Заказ поставщику отправлен", ["purchase_order_received"] = "Принят товар по заказу поставщику",
        ["purchase_order_cancelled"] = "Отменён заказ поставщику", ["purchase_order_closed"] = "Закрыт заказ поставщику",
        ["sales_order_created"] = "Создан заказ клиента", ["sales_order_confirmed"] = "Подтверждён заказ клиента", ["sales_order_reserved"] = "Зарезервирован товар по заказу",
        ["sales_order_released"] = "Снят резерв заказа", ["sales_order_cancelled"] = "Отменён заказ клиента", ["sales_order_closed"] = "Закрыт заказ клиента",
        ["shipment_posted"] = "Проведена отгрузка", ["shipment_delivered"] = "Подтверждена доставка", ["customer_return_posted"] = "Проведён возврат клиента",
        ["vehicle_created"] = "Добавлен автомобиль", ["vehicle_updated"] = "Изменён автомобиль", ["driver_created"] = "Добавлен водитель", ["driver_updated"] = "Изменён водитель",
        ["trip_created"] = "Создан рейс", ["trip_shipment_added"] = "Отгрузка добавлена в рейс", ["trip_shipment_removed"] = "Отгрузка исключена из рейса",
        ["trip_loading"] = "Начата загрузка рейса", ["trip_in_progress"] = "Рейс выехал", ["trip_completed"] = "Рейс завершён", ["trip_cancelled"] = "Рейс отменён", ["trip_planned"] = "Рейс возвращён в план",
        ["vehicle_expense_created"] = "Добавлен расход автопарка", ["vehicle_maintenance_done"] = "Выполнено обслуживание", ["vehicle_maintenance_cancelled"] = "Отменено обслуживание",
        ["campaign_created"] = "Создана маркетинговая кампания", ["campaign_active"] = "Кампания запущена", ["campaign_completed"] = "Кампания завершена", ["campaign_cancelled"] = "Кампания отменена",
        ["campaign_expense_created"] = "Добавлен расход кампании",
        ["crm_interaction_created"] = "Добавлено взаимодействие с партнёром", ["crm_next_action_done"] = "Выполнен следующий шаг CRM",
    };

    internal static readonly Dictionary<string, string> AuditEntities = new()
    {
        ["trade_equipment"] = "Торговое оборудование", ["TradeEquipment"] = "Торговое оборудование",
        ["product"] = "Товар", ["Product"] = "Товар", ["ProductPackage"] = "Упаковка товара", ["ProductPrice"] = "Цена товара", ["price_list"] = "Прайс-лист", ["PriceList"] = "Прайс-лист",
        ["brand"] = "Бренд", ["Brand"] = "Бренд", ["manufacturer"] = "Производитель", ["Manufacturer"] = "Производитель", ["product_category"] = "Товарная категория", ["ProductCategory"] = "Товарная категория",
        ["counterparty"] = "Контрагент", ["PartnerProfile"] = "Профиль партнёра", ["warehouse"] = "Склад", ["Warehouse"] = "Склад", ["WarehouseZone"] = "Складская зона", ["StorageLocation"] = "Ячейка склада",
        ["StockLot"] = "Партия товара", ["StockMovement"] = "Складское движение", ["stock_document"] = "Складской документ", ["StockDocument"] = "Складской документ", ["StockDocumentLine"] = "Строка складского документа",
        ["purchase_order"] = "Заказ поставщику", ["PurchaseOrder"] = "Заказ поставщику", ["PurchaseOrderLine"] = "Строка заказа поставщику",
        ["sales_order"] = "Заказ клиента", ["SalesOrder"] = "Заказ клиента", ["SalesOrderLine"] = "Строка заказа клиента", ["StockReservation"] = "Резерв товара",
        ["shipment"] = "Отгрузка", ["Shipment"] = "Отгрузка", ["ShipmentLine"] = "Строка отгрузки", ["customer_return"] = "Возврат клиента", ["CustomerReturn"] = "Возврат клиента", ["CustomerReturnLine"] = "Строка возврата",
        ["vehicle"] = "Автомобиль", ["Vehicle"] = "Автомобиль", ["driver"] = "Водитель", ["Driver"] = "Водитель", ["trip"] = "Рейс", ["DeliveryTrip"] = "Рейс", ["vehicle_expense"] = "Расход автопарка", ["VehicleExpense"] = "Расход автопарка",
        ["campaign"] = "Маркетинговая кампания", ["MarketingCampaign"] = "Маркетинговая кампания", ["MarketingExpense"] = "Расход кампании",
        ["partner_interaction"] = "Взаимодействие с партнёром", ["PartnerInteraction"] = "Взаимодействие с партнёром",
    };
}
