# V10.0 — контракты интеграции между модулями

Владелец документа: AGENT 05. Изменения контрактов — через заявку интегратору.

## 1. Подключение модуля

```csharp
// Infrastructure/DependencyInjection.cs: одна строка на модуль
services.AddFinance(configuration);      // 02
services.AddDistribution(configuration); // 03
services.AddAnalytics(configuration);    // 04

// Api/Controllers/ApiEndpoints.cs, MapCashApi: одна строка на модуль
app.MapFinanceApi();      // /api/finance/...,      /api/integration/v1/...
app.MapDistributionApi(); // /api/distribution/...
app.MapAnalyticsApi();    // /api/analytics/...
```

Новые сущности: `Domain/Entities/<Module>/`. Конфигурации EF: `Infrastructure/Persistence/Configurations/<Module>/` (`IEntityTypeConfiguration`). Новые маршруты API получают префикс модуля; существующие `/api/...` маршруты V8.1 не меняются.

## 2. Денежные проводки (владелец 02)

Модули 03 и 04 **не пишут** в `CashOperations`, `BankTransactions` и `Settlements` напрямую. Деньги проходят только через сервисы 02:

| Нужно | Сервис 02 | Гарантии |
|---|---|---|
| Оплата покупателя наличными | `ILedgerService` / ПКО через `IOperationService` | Serializable, порядок блокировок operation → cashbox → shift, `RequestKey` |
| Возникновение долга покупателя при отгрузке | `ISettlementService.CreateReceivable(...)` (контракт 02) | Идемпотентность по `(SourceModule, SourceDocumentId)` |
| Долг поставщику при приёмке закупки | `ISettlementService.CreatePayable(...)` | То же |
| Отмена отгрузки или закупки | Сторно соответствующего документа 02 | Проведённое не правится |

Документы 03 хранят ссылку на финансовый документ (`SettlementId`, `OperationId`), но не его сумму-копию в качестве истины. Источник истины по остаткам — `IBalanceService` (касса) и банковский сервис 02.

## 3. Справочники

| Справочник | Источник | Потребители |
|---|---|---|
| Организация, филиалы | существующие `Organization`, `Branch` | все |
| Контрагенты и партнёры | `Counterparty` + расширения 03 (D-004) | 02, 03, 04 |
| Валюты | существующий `Currency` | 02, 03 |
| Пользователи, роли, доступ к кассам | существующие `User`, `Role`, `CashAccess` | все |

## 4. Права доступа

Роли V8.1: `admin, accountant, cashier, manager, auditor`. В V10.1 добавлены ERP-роли `storekeeper, sales_rep, logistician, marketer` (D-016). Действующая матрица — [`docs/v10/RBAC_MATRIX.md`](RBAC_MATRIX.md); историческая матрица V8.1 — [`docs/v8.1/RBAC_MATRIX.md`](../v8.1/RBAC_MATRIX.md). `AccessMiddleware` и `BranchScope` применяются ко всем новым эндпоинтам.

## 5. Общие требования к каждому новому документу

- суммы: `decimal`/`numeric(18,2)`, в JSON — строки; количества: `numeric(18,3)`;
- `RequestKey` уникален в паре `(CreatedBy, RequestKey)`: повтор с тем же телом возвращает сохранённую строку, с другим — 409;
- статусы `draft → posted → reversed`; posted неизменяем (триггер в БД по образцу `ImmutableLedger`);
- каждое бизнес-событие — `Audit.Add` и читаемое имя в `AuditEndpoints.Actions`;
- ошибки — `BusinessException` с русским текстом, перевод в `tg-<module>.js`;
- CSV через `Csv.File` (защита от формул), лимит 10 000 строк.

## 6. Аналитика и AI (владелец 04)

Только чтение. Доступ через сервисы чтения модулей или read-only запросы `AsNoTracking`. Результаты помечаются `kind: "forecast"`; рекомендации не создают документов автоматически.
