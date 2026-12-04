# Agent 02 — Financial Research

Дата проверки: 2026-12-04.

Практический baseline сверялся с ERPNext: банковская сверка должна импортировать строки выписки, сопоставлять их с проведёнными документами, явно отражать комиссии и объяснять остаточную разницу. Это соответствует `BankStatementImport`, `BankStatementLine`, `StatementMatchInput` и `StatementParser` в Agent 02. Нормативные выводы не делаются: бухгалтерские и печатные формы требуют проверки профильным специалистом в Таджикистане.

Источники: [ERPNext Bank Reconciliation](https://docs.frappe.io/erpnext/bank-reconciliation), [ERPNext Payment Entry](https://docs.frappe.io/erpnext/payment-entry), [ERPNext Payment Reconciliation](https://docs.frappe.io/erpnext/payment-reconciliation), [Tax Code of Tajikistan](https://andoz.tj/docs/kodex/Kodex_14_05_2025_Nav_ENG_en.pdf).

| Функция | Текущая реализация | Профессиональный ориентир | Улучшение | Приоритет |
|---|---|---|---|---|
| Банковские счета | Domain/API/сервис Agent 02 | счёт связан с банком, валютой и ledger | PostgreSQL integration tests | P0 |
| Выписки | CSV/XLSX parser и import DTO | preview, duplicate detection, matching | DB replay и contract tests | P0 |
| Сверка | statement match DTO/service | closing balance и объяснение разницы | banking suite | P0 |
| Approval limits | rules/service/API | maker-checker и лимиты | role/branch/category scenarios | P1 |
| Treasury | budget/planned payments/transit | plan-vs-actual, overdue and forecast | API/UI integration | P1 |
| Debts | settlement/aging rules | allocation without double repayment | concurrency tests | P0 |
