# V10.1 — аудит реализации

Дата: 5 декабря 2026. Версия **10.1.0** (база — V10.0, коммит `51c8ce4`). Что осталось — [NOT_IMPLEMENTED.md](NOT_IMPLEMENTED.md); итог выпуска с тестами по модулям — [FINAL_V10_1_RELEASE_REPORT.md](../FINAL_V10_1_RELEASE_REPORT.md).

## 1. Итог

| Группа | Кол-во | Модули |
|---|---|---|
| Реализовано и подтверждено тестами V10.1 (VERIFIED) | 31 из 32 | M01–M24, M26–M32 |
| Частично (PARTIAL) | 1 | M25 Local AI — не проверена реальная модель Ollama (не установлена) |

Блокер V10.0 (CRM без миграции) устранён. Новые в V10.1: CRM (M06), сценарии (M14), Integration API (M31), ERP-роли и RBAC.

## 2. Что реализовано

| ID | Модуль | Приор. | Где в коде | Чем подтверждено |
|---|---|---|---|---|
| M01 | Company Management | P2 | `CompanyPage.jsx`, `Organization` | сборка, e2e-навигация |
| M02 | Branch Management | P1 | `BranchesPage.jsx`, `Authorization/BranchScope.cs` | security 23/23, v10 (чужой филиал) |
| M03 | Employee Management | P2 | `UserEndpoints.cs`, `CashAccess` | security, integration. HR вне объёма (D-005) |
| M04 | Partner Management | P1 | `PartnerProfile`, `PartnersPage.jsx` | v10 (кредитный лимит) |
| M05 | Manufacturer & Brand | P2 | `Brand`, `Manufacturer`, `CatalogEndpoints.cs` | catalog 92/92 |
| M07 | Cash Management | P0 | `LedgerService`, `BalanceService`, смены, переводы | xUnit 144/144, integration 48/48, ledger-integrity 7/7, e2e 15/15 |
| M08 | Banking | P1 | `FinanceBankEndpoints.cs`, `FinanceStatementEndpoints.cs`, импорт CSV-выписок | v10 (частичное погашение, запрет переплаты, сторно) |
| M09 | Treasury | P2 | `FinanceTreasuryEndpoints.cs`, `FinanceTransitEndpoints.cs`, `Budget`, `PlannedPayment` | v10 |
| M10 | Accounts Receivable | P1 | `FinanceDebtEndpoints.cs`, `Settlement` | v10 (долг из отгрузки, оплата из банка) |
| M11 | Accounts Payable | P1 | `FinancePaymentRequestEndpoints.cs` | v10 (заявка гасит долг поставщику) |
| M12 | Approval Workflow | P1 | `FinanceApprovalLimitEndpoints.cs`, `ApprovalPolicyRules.cs` | v10, v81 19/19 (без самосогласования) |
| M13 | Collection Management | P1 | `RepresentativeReceipt`, `CashTransit` | integration, e2e |
| M15 | Product Management | P1 | `Product`, `ProductPackage`, `PriceList` | catalog |
| M16 | Procurement | P2 | `ProcurementEndpoints.cs` | v10 (частичная и конкурентная приёмка) |
| M17 | Warehouse | P1 | `Warehouse`, `WarehouseZone`, `StorageLocation`, `StockDocument` | catalog, v10 |
| M18 | Inventory | P1 | `StockBalance`, `StockLot`, `StockReservation` (FEFO) | v10 (конкурентные резервы) |
| M19 | Sales | P1 | `SalesEndpoints.cs`, `SalesService` | v10 (скидка, версия, кредитный лимит, возвраты) |
| M20 | Distribution | P2 | `CustomerReturn`, `Shipment` | v10 |
| M21 | Logistics | P3 | `DeliveryTrip`, `LogisticsEndpoints.cs` | v10 |
| M22 | Fleet | P3 | `Vehicle`, `Driver`, `VehicleExpense` | v10 (топливо к банковскому платежу один раз) |
| M23 | Marketing | P3 | `MarketingCampaign`, `MarketingExpense` | v10 |
| M24 | Business Intelligence | P2 | `AnalyticsService`, `InsightsPage.jsx`, `DashboardPage.jsx` | замеры 10k/50k/100k документов |
| M26 | Notifications | P2 | уведомления в шапке из `/dashboard` и казначейства | e2e. Почта (v811) не проверялась |
| M27 | Reports | P1 | `ReportEndpoints.cs`, `PdfReport`, `Csv.File` | integration |
| M28 | Security | P0 | `AccessMiddleware`, 2FA, CSRF, rate limit | security 23/23, v81 19/19, npm/NuGet audit чистые |
| M29 | Audit | P0 | триггеры `ImmutableLedger`, `AuditEvents` | integration, e2e |
| M30 | Backup & DR | P1 | `BackupService`, `BackupCrypto`, `RecoveryEndpoints` | features 8/8 (восстановление в отдельную базу) |
| M32 | System Administration | P2 | пользователи, копии, настройки, сеансы | e2e |

## 3. Доработано в V10.1

| ID | Что сделано | Чем подтверждено |
|---|---|---|
| M06 CRM | Миграция `V10PartnerInteractions`, время выполнения шага в ответе совпадает с базой | v101: 5 тестов |
| M14 Financial Planning | `BudgetScenario`, три базовых сценария, `/api/finance/scenarios` (прогноз, сравнение), вкладка «Сценарии» | xUnit `ForecastRulesTests` (5), v101: 3 теста |
| M25 Local AI | Тесты с подменным Ollama, расширен классификатор вопросов | xUnit `AssistantGuardTests`, v101: 5 тестов |
| M28 Security / RBAC | ERP-роли, изоляция `erp_scope`, свои заказы торгового представителя; refresh не выдаёт токены заблокированному сеансу; чужие неудачные входы не блокируют известное рабочее место | v101: 6 тестов, v811: 8/8 |
| M31 Integration API | Ограничение частоты, фильтр `from`, документация | v101: 6 тестов |

## 4. Сквозные требования

| ID | Требование | Статус |
|---|---|---|
| X-01 | Сценарий защиты | e2e `workday.mjs` 15/15 на версии 10.1 |
| X-02 | Финансовые инварианты | ledger-integrity 7/7, v10, v101 (сценарии не создают проводок) |
| X-03 | Обновление БД | Миграции применяются к пустой базе и к тестовой схеме; копия рабочей базы компании не проверялась |
| X-04 | CI | Набор v101 добавлен в `verify.yml`; результат на итоговом коммите — в отчёте выпуска |
| X-05 | Нет секретов в репозитории | `.env`, `.runtime/` в `.gitignore`; diff проверен перед коммитом |
| X-06 | Версия | 10.1.0 (package.json, Directory.Build.props, APP_VERSION, CHANGELOG) |

## 5. Перед пилотным внедрением (эксплуатация, не код)

1. Обновление на копии рабочей базы компании со сверкой остатков касс, документов и аудита до и после.
2. Восстановление рабочей резервной копии на отдельном сервере и сверка итогов.
3. `Security:RequireTwoFactor=true`, SMTP, HTTPS, выгрузка копий за пределы сервера.
4. Приёмка с сотрудниками и нагрузочная проверка на целевом сервере.
