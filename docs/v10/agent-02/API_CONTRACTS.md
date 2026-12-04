# Agent 02 — контракты API V10 (продажи, логистика, маркетинг, банк, согласования)

Ветка `feature/v10-agent02-core`. Общие правила — как в ядре (CLAUDE.md):

- Все пути с префиксом `/api`. Заголовки: `Authorization: Bearer …`, `X-Faiza-Request: 1`.
- Деньги и количества в JSON — **строки** (`"64.80"`, `"6.000"`); на вход принимаются числа или строки.
- Ошибки — ProblemDetails `{title, status, detail, code?}`; `detail` — русский текст для `t(p.detail)`.
- Создающие запросы несут `requestKey` (GUID). Повтор того же запроса → `200` с сохранённым объектом, тот же ключ с другими данными → `409`.
- Действия над документами с версией принимают `expectedVersion`; устаревшая версия → `409`.
- Чужой филиал получает `404` (объект «не существует»), недостаточная роль — `403`.

## Роли

| Область | Чтение | Запись |
|---|---|---|
| Заказы клиентов, отгрузки, доставка, возвраты | admin, accountant, manager, auditor | admin, manager |
| Автопарк, водители, рейсы | admin, accountant, manager, auditor | admin, manager |
| Расходы автопарка, расходы кампаний | admin, accountant, manager, auditor | admin, manager, accountant |
| Кампании | admin, accountant, manager, auditor | admin, manager |
| Закупки | admin, accountant, manager, auditor | admin, manager |
| Погашение долга банком `allocate-bank` | — | admin, accountant |
| Заявки на платёж: создать, изменить, отправить, отменить, провести | admin, accountant, manager, auditor | admin, accountant |
| Заявки на платёж: согласовать, отклонить | — | accountant, manager (не автор, с доступом к филиалу счёта) |

## Закупки (исправлено)

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| POST | `/distribution/purchase-orders` | `{supplierId, warehouseId, orderDate, expectedDate?, note?, lines:[{productId, quantity, unitPrice}], requestKey}` | `201` заказ: `{id, number, supplierId, warehouseId, orderDate, expectedDate, status, note, lines:[{id, productId, orderedQuantity, receivedQuantity, unitPrice}], total}` |
| POST | `/distribution/purchase-orders/{id}/order` | — | заказ, `status: "ordered"` |
| POST | `/distribution/purchase-orders/{id}/cancel` | `{reason}` | заказ: без приёмок — `cancelled`, частично принятый — закрывается `received` |
| POST | `/distribution/purchase-orders/{id}/receive` | `{requestKey, date, reason?, lines:[{productId, quantity, lotNumber?, productionDate?, expiryDate?, locationId}]}` | `{id, number, status: "partial"\|"received", stockDocumentId, settlementId, replayed}` |

Приёмка: склад +, кредиторка поставщику (`Settlements`, `sourceModule: "purchases"`, `sourceDocumentType: "goods_receipt"`), срок = дата + `paymentTermsDays` профиля поставщика.

## Продажи

Статусы заказа: `draft → confirmed → reserved → partially_shipped → shipped → delivered → closed`; `cancelled` — до первой отгрузки.

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| GET | `/distribution/sales-orders?status=&customerId=&page=&pageSize=` | — | `{page, pageSize, total, items:[Order]}` |
| GET | `/distribution/sales-orders/{id}` | — | `{order: Order, reservations:[{id, salesOrderLineId, lotId, lot, expiryDate, locationId, remaining}], shipments:[Shipment]}` |
| POST | `/distribution/sales-orders` | `{customerId, warehouseId, priceListId?, representativeId?, orderDate, deliveryDate?, note?, lines:[{productId, quantity, unitPrice?, discountPercent}], requestKey}` | `201 Order` |
| POST | `/distribution/sales-orders/{id}/confirm` | `{expectedVersion}` | `Order`; `409` при превышении кредитного лимита |
| POST | `/distribution/sales-orders/{id}/reserve` | `{expectedVersion}` | `Order`; резерв FEFO, `409` если товара не хватает (частичного резерва нет) |
| POST | `/distribution/sales-orders/{id}/release` | `{expectedVersion}` | `Order` → `confirmed` |
| POST | `/distribution/sales-orders/{id}/cancel` | `{expectedVersion, reason}` | `Order` → `cancelled`, резерв снят |
| POST | `/distribution/sales-orders/{id}/close` | `{expectedVersion, reason?}` | `Order` → `closed`, остаток резерва снят |
| POST | `/distribution/sales-orders/{id}/shipments` | `{requestKey, date, lines: null \| [{salesOrderLineId, quantity}]}` | `201 Shipment` (`lines: null` — всё зарезервированное) |
| GET | `/distribution/shipments?status=&tripId=&from=&to=&page=` | — | `{page, pageSize, total, items:[Shipment]}` |
| GET | `/distribution/shipments/{id}` | — | `{shipment: Shipment, returns:[Return]}` |
| POST | `/distribution/shipments/{id}/deliver` | `{receivedByName, note?}` | `Shipment` → `delivered`; в рейсе — только когда рейс `in_progress` |
| POST | `/distribution/shipments/{id}/returns` | `{requestKey, date, reason, fromRoute, lines:[{shipmentLineId, quantity, locationId, state?: "available"\|"quarantine"\|"blocked"}]}` | `201 Return` |

`Order = {id, number, customerId, warehouseId, priceListId, representativeId, orderDate, deliveryDate, status, totalAmount, note, cancelReason, version, createdAt, confirmedAt, lines:[{id, productId, quantity, unitPrice, discountPercent, amount, reservedQuantity, shippedQuantity, returnedQuantity}]}`

`Shipment = {id, number, salesOrderId, warehouseId, date, status: "posted"|"delivered"|"returned", amount, weightKg, settlementId, tripId, receivedByName, deliveryNote, deliveredAt, createdAt, lines:[{id, salesOrderLineId, productId, lotId, locationId, quantity, amount, returnedQuantity}]}`

`Return = {id, number, shipmentId, date, reason, fromRoute, amount, settlementId, createdAt, lines:[{id, shipmentLineId, quantity, amount, locationId, state}]}`

Деньги: отгрузка создаёт дебиторку (`sourceModule: "sales"`, `"shipment"`), возврат — обязательство перед клиентом (`"customer_return"`, кредиторка). Оплата — существующие `/settlements/{id}/allocate` (касса) и новый `/settlements/{id}/allocate-bank`.

## Логистика

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| GET/POST | `/distribution/vehicles`, PUT `/distribution/vehicles/{id}` | `{branchId, plateNumber, model, capacityKg, refrigerated, active?}` | `{id, branchId, plateNumber, model, capacityKg, refrigerated, active}` |
| GET/POST | `/distribution/drivers`, PUT `/distribution/drivers/{id}` | `{branchId, fullName, phone?, licenseNumber, userId?, active?}` | `{id, branchId, fullName, phone, licenseNumber, userId, active}` |
| GET | `/distribution/trips?from=&to=&status=` | — | `[{trip: Trip, loadKg, capacityKg, shipments, delivered}]` |
| POST | `/distribution/trips` | `{date, vehicleId, driverId, route?, note?, requestKey}` | `201 Trip`; `409`, если у машины или водителя уже есть незавершённый рейс на дату |
| POST / DELETE | `/distribution/trips/{id}/shipments/{shipmentId}` | — | `{tripId, shipmentId, loadKg, capacityKg}` / `204`; `409` при перегрузе или охлаждаемом товаре без рефрижератора |
| POST | `/distribution/trips/{id}/status` | `{status: "loading"\|"in_progress"\|"completed"\|"cancelled"\|"planned", odometer?, note?}` | `Trip` |
| GET | `/distribution/vehicle-expenses?vehicleId=&from=&to=` | — | `{items:[Expense], totals:[{kind, amount, liters}]}` |
| POST | `/distribution/vehicle-expenses` | `{vehicleId, tripId?, kind: "fuel"\|"maintenance"\|"repair"\|"other", status?: "done"\|"planned", date, amount, liters?, odometer?, description, operationId?, bankTransactionId?, requestKey}` | `201 Expense` |
| POST | `/distribution/vehicle-expenses/{id}/close` | `{done, amount?, operationId?, bankTransactionId?, note?}` | `Expense` |

`Trip = {id, number, branchId, date, vehicleId, driverId, status, route, startOdometer, endOdometer, note, startedAt, completedAt, createdAt}`. GPS не моделируется.

## Маркетинг

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| GET | `/distribution/campaigns?status=` | — | `[{campaign: Campaign, spent, remaining}]` |
| POST | `/distribution/campaigns` | `{name, kind: "promotion"\|"tasting"\|"merchandising"\|"brand_promotion"\|"advertising", brandId?, branchId?, counterpartyId?, contractReference?, startDate, endDate, budget, note?, requestKey}` | `201 Campaign` |
| POST | `/distribution/campaigns/{id}/status` | `{status: "active"\|"completed"\|"cancelled", note?}` | `Campaign` |
| GET/POST | `/distribution/campaigns/{id}/expenses` | `{date, amount, description, operationId? \| bankTransactionId? \| payableDueDate?, requestKey}` — ровно одно основание | `201 {id, campaignId, date, amount, description, operationId, bankTransactionId, settlementId, createdAt}` |
| GET | `/distribution/campaigns/{id}/effect` | — | `{campaign, plan:{budget, spent, remaining, overBudget}, period, effect:{sufficient, method, campaignSales, baselineSales, uplift, expenses, roi, reason}}` |

`effect.sufficient = false` с `reason`, если кампания не завершена, нет бренда, мало продаж в базовом периоде (< 5 доставок) или нет расходов. ROI без валовой маржи (методика в `effect.method`).

## Банк

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| POST | `/settlements/{id}/allocate-bank` | `{bankTransactionId, amount}` | `{id, totalAmount, paidAmount, remaining, status}` |
| GET | `/settlements/{id}/payments` (существующий) | — | теперь включает `bankTransactionId`, `bankAccountId` (у кассовых — `cashboxId`) |
| POST | `/finance/bank-transactions` (существующий) | — | `409 {code: "approval_required"}` для платежа выше порога — оформляется заявка |

Сторно банковской строки снимает её погашения (задолженность снова открыта).

## Заявки на банковский платёж

Статусы: `draft → pending_approval → approved | rejected → posted`, `cancelled` до проведения.

| Метод | Путь | Тело | Ответ |
|---|---|---|---|
| GET | `/finance/payment-requests?status=&page=` | — | `{page, pageSize, total, items:[{request: Request, canDecide}]}` |
| GET | `/finance/payment-requests/{id}/history` | — | `{request, decisions:[{id, action, actorId, actor, reason, amount, timestampUtc}]}` |
| POST | `/finance/payment-requests` | `{bankAccountId, date, kind: "payment"\|"fee", amount, description, reference?, counterpartyId?, categoryId?, settlementId?, requestKey}` | `201 Request` |
| PUT | `/finance/payment-requests/{id}?expectedVersion=N` | как при создании | `Request` → `draft` (повторное согласование) |
| POST | `/finance/payment-requests/{id}/submit\|approve\|reject\|cancel\|post` | `{expectedVersion, reason?}` (reason обязателен для reject и cancel) | `Request` |

`Request = {id, number, bankAccountId, date, kind, amount, description, reference, counterpartyId, categoryId, settlementId, status, requiredApprovals, rejectionReason, bankTransactionId, version, createdBy, createdAt, submittedAt, postedAt}`. Проведение повторно проверяет уровни, полномочия согласующих и остаток; повтор возвращает тот же `bankTransactionId`.

## Для аналитики (Agent 03) — только чтение

Подтверждённые продажи = `DistShipments.Status = 'delivered'` (сумма строк минус `DistCustomerReturnLines.Amount`). Дебиторка/кредиторка — `Settlements` с `SourceModule` `sales | purchases | marketing`. Резерв — `DistStockBalances.Reserved` (совпадает с суммой активных `DistStockReservations`; проверка `stock_reserved_mismatch` в `/finance/integrity`).
