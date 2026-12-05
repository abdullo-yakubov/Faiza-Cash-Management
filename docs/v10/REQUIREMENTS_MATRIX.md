# V10.0 — матрица требований

Состояние на 5 декабря 2026, версия **10.1.0** (после V10.0 — коммит `51c8ce4`). Итог V10.1 — [FINAL_V10_1_RELEASE_REPORT.md](../FINAL_V10_1_RELEASE_REPORT.md). Статусы ниже обновлены после прогона V10.1.

Статусы: VERIFIED — реализовано и подтверждено тестом или проверкой; PARTIAL — реализовано частично; NOT_STARTED — вне объёма 10.0.0. Процентов готовности нет.

| ID | Модуль | Приоритет | Статус | Доказательства / пробелы |
|---|---|---|---|---|
| M01 | Company Management | P2 | VERIFIED | `CompanyPage`, сведения о компании и инфраструктуре (Agent 01), сборка и e2e-навигация |
| M02 | Branch Management | P1 | VERIFIED | `BranchesPage`, `BranchScope`; доступ другого филиала запрещён — v10 (закупки, продажи), security 23/23 |
| M03 | Employee Management | P2 | VERIFIED | Пользователи, роли, доступ к кассам; HR вне объёма (D-005); security, integration |
| M04 | Partner Management | P1 | VERIFIED | Профили партнёров: роли, отсрочка, кредитный лимит, статус — API и форма; v10 (кредитный лимит) |
| M05 | Manufacturer & Brand | P2 | VERIFIED | `/distribution/brands`, `/manufacturers`, `CatalogPage`; catalog 92/92 |
| M06 | CRM | P3 | VERIFIED | Журнал взаимодействий (`CrmEndpoints.cs`), миграция `V10PartnerInteractions`; v101: создание, история, повтор ключа, 409, проверка ввода, очередь шагов, аудит, роли, параллельные запросы. Изоляция по филиалам не применяется — контрагенты общие (D-018) |
| M07 | Cash Management | P0 | VERIFIED | xUnit 144/144, integration 48/48, ledger-integrity 7/7, e2e рабочий день 15/15 |
| M08 | Banking Management | P1 | VERIFIED | Счета, операции, выписки; v10: частичное погашение, запрет переплаты, сторно |
| M09 | Treasury | P2 | VERIFIED | Платёжный календарь, бюджеты, деньги в пути (`FinanceTreasuryEndpoints`, `FinanceTransitEndpoints`); v10 |
| M10 | Accounts Receivable | P1 | VERIFIED | Задолженность покупателя из отгрузки, оплата из банка, aging и сверка (`FinanceDebtEndpoints`); v10 |
| M11 | Accounts Payable | P1 | VERIFIED | Долг поставщику из приёмки, платёжная заявка его погашает; v10 |
| M12 | Approval Workflow | P1 | VERIFIED | Многоуровневые лимиты (`FinanceApprovalLimitEndpoints`, `IApprovalPolicy`), без самосогласования; v10, v81 |
| M13 | Collection Management | P1 | VERIFIED | Расписки представителей, деньги в пути; integration, e2e |
| M14 | Financial Planning | P3 | VERIFIED | Бюджеты план-факт, платёжный календарь, сценарии (`BudgetScenario`, `/api/finance/scenarios`, вкладка «Сценарии»); xUnit `ForecastRulesTests`, v101: сравнение, прогноз, разрыв, отсутствие проводок, роли |
| M15 | Product Management | P1 | VERIFIED | Товары, упаковки, прайсы, форма создания; catalog |
| M16 | Procurement | P2 | VERIFIED | Заказ, частичная приёмка, конкурентные приёмки не превышают заказ; v10 |
| M17 | Warehouse Management | P1 | VERIFIED | Склады, зоны, ячейки, складские документы; catalog, v10 |
| M18 | Inventory Management | P1 | VERIFIED | Остатки, партии, FEFO-резерв, конкурентные резервы не превышают остаток; v10 |
| M19 | Sales Management | P1 | VERIFIED | Прайс, скидка, версия, кредитный лимит, отгрузка, возвраты; v10 |
| M20 | Distribution Management | P2 | VERIFIED | Маршрутные возвраты, отгрузки по рейсам; v10 |
| M21 | Logistics Management | P3 | VERIFIED | Рейсы: вместимость, доставка в пути, завершение; v10, форма рейса |
| M22 | Fleet Management | P3 | VERIFIED | Автомобили, водители, топливо привязано к банковскому платежу один раз, ТО; v10 |
| M23 | Marketing Management | P3 | VERIFIED | Кампании, расходы через один финансовый документ, эффект после завершения; v10 |
| M24 | Business Intelligence | P2 | VERIFIED | Dashboard и аналитика финансов/дистрибуции; замеры 10k/50k/100k документов |
| M25 | Local AI Analytics | P3 | PARTIAL | Ответы по фактам с `AssistantGuard`; v101 с подменным Ollama: принятый ответ, отклонение выдуманных чисел, SQL и секретов, недоступность модели, BranchScope, 15 вопросов. Реальная модель Ollama не проверялась — на машине не установлена. ML.NET не используется (D-017) |
| M26 | Notifications | P2 | VERIFIED | Уведомления в шапке (`/dashboard`, казначейство), почта восстановления; v811 требует Mailpit — не запускался |
| M27 | Reports | P1 | VERIFIED | JSON, CSV, PDF, лимит 10 000 строк; integration |
| M28 | Security | P0 | VERIFIED | security 23/23, v81 19/19, ERP-роли и `erp_scope` (v101), матрица `RBAC_MATRIX.md`, CSRF, ограничение частоты, npm и NuGet аудит без уязвимостей |
| M29 | Audit | P0 | VERIFIED | Append-only триггеры; integration, e2e «журнал аудита» |
| M30 | Backup & DR | P1 | VERIFIED | features: восстановление в отдельную базу, проверка итогов и удаление; e2e; восстановление рабочей базы не выполнялось |
| M31 | Integration API | P3 | VERIFIED | `/api/integration/v1` (`IntegrationEndpoints.cs`), ограничение частоты, фильтр `from`; v101: 401/403, создание, повтор, конфликт, параллельная отправка, задолженность, филиалы, выгрузка платежей; `docs/INTEGRATION_API.md` |
| M32 | System Administration | P2 | VERIFIED | Пользователи, копии, настройки, сеансы; e2e |

## Сквозные требования

| ID | Требование | Статус | Доказательства |
|---|---|---|---|
| X-01 | Дипломный сценарий защиты | VERIFIED | e2e `workday.mjs` 15/15 на 360–1920 px |
| X-02 | Финансовые инварианты | VERIFIED | ledger-integrity 7/7, v10 (конкурентность, идемпотентность), диагностика целостности 31/31 без нарушений |
| X-03 | Обновление БД V8.1 → V10 без потерь | VERIFIED | Синтетическая база V8.1 (`6fd5687`): 5 миграций, повтор — 0, контрольные итоги совпали. Копия рабочей базы компании не проверялась |
| X-04 | CI зелёный без отключённых тестов | см. FINAL_READINESS_REPORT | GitHub Actions `verify.yml`, набор V10 добавлен |
| X-05 | Нет секретов в репозитории | VERIFIED | Скан публикуемых изменений; `.env`, `.runtime/`, резервные копии не публикуются |
| X-06 | Версия 10.0.0 | VERIFIED | `frontend/package.json`, корневой `package.json`, CHANGELOG |
