# V10.0 — матрица требований

Дополнение от 5 декабря: интеграция содержит формы управления профилями партнёров, создания товара, заказов, рейсов, автомобилей и кампаний, действия приёмки, проведения складских документов и резервирования, банковские операции и платёжный календарь. Статусы таблицы ниже относятся к исходной базе аудита. Актуальные проверки и пробелы собраны в [FINAL_READINESS_REPORT.md](FINAL_READINESS_REPORT.md).

Статусы: VERIFIED, PARTIAL, FAILED, BLOCKED, NOT_STARTED, NOT_APPLICABLE (протокол, раздел 14). Процентов готовности нет.

Слои проверки: D — домен, DB — база/миграция, BL — бизнес-логика, API, AU — авторизация, UI, T — тесты, DOC — документация.

Состояние на базе `4d0da53`, аудит AGENT 05 от 04.12.2026. Доказательство «V8.1» означает реализацию в коде, покрытую существующими xUnit и API-сьютами. API-сьюты с БД в аудите V10 **ещё не перезапускались** (см. `agent-05/TEST_RESULTS.md`), поэтому существующие модули пока PARTIAL, а не VERIFIED.

| ID | Модуль | Приоритет | Владелец | Есть в базе | Статус | Доказательства / пробелы |
|---|---|---|---|---|---|---|
| M01 | Company Management | P2 | 01 | D, DB (`Organization`) | PARTIAL | Нет UI карточки компании; исследование faiza.tj не проведено |
| M02 | Branch Management | P1 | 01/02 | D, DB, BL, API, AU, UI (`BranchesPage`) | PARTIAL | V8.1; нужен перезапуск API-сьютов |
| M03 | Employee Management | P2 | 04 | Пользователи, роли, доступ к кассам (`UsersPage`) | PARTIAL | HR вне объёма (D-005) |
| M04 | Partner Management | P1 | 03 | `Counterparty` (имя, тип, ИНН, контакт) | PARTIAL | Нет ролей партнёра, договоров, условий оплаты (D-004) |
| M05 | Manufacturer & Brand | P2 | 03 | — | NOT_STARTED | |
| M06 | CRM | P3 | 03 | — | NOT_STARTED | |
| M07 | Cash Management | P0 | 02 | Все слои; триггеры неизменяемости; идемпотентность | PARTIAL | Ядро диплома. xUnit 83/83 на базе; API-сьюты `integration`, `ledger-integrity`, `p0-cases` не перезапущены |
| M08 | Banking Management | P1 | 02 | — | NOT_STARTED | План 02, п. 2 |
| M09 | Treasury | P2 | 02 | — | NOT_STARTED | План 02, п. 4 |
| M10 | Accounts Receivable | P1 | 02 | `Settlement`, `PaymentAllocation`, `DebtsPage` | PARTIAL | Нет aging-отчёта и акта сверки (план 02, п. 5) |
| M11 | Accounts Payable | P1 | 02 | `Settlement` (направление «мы должны») | PARTIAL | Как M10 |
| M12 | Approval Workflow | P1 | 02 | `OperationApproval`, `ApprovalsPage` (V8.1) | PARTIAL | Один уровень; нет лимитов по ролям (план 02, п. 3) |
| M13 | Collection Management | P1 | 02 | `RepresentativeReceipt`, `RepresentativesPage` | PARTIAL | Нет инкассации и «денег в пути» (план 02, п. 6) |
| M14 | Financial Planning | P3 | 02 | — | NOT_STARTED | Бюджеты, план-факт |
| M15 | Product Management | P1 | 03 | — | NOT_STARTED | |
| M16 | Procurement | P2 | 03 | — | NOT_STARTED | Долг поставщику через контракт 02 |
| M17 | Warehouse Management | P1 | 03 | — | NOT_STARTED | |
| M18 | Inventory Management | P1 | 03 | — | NOT_STARTED | |
| M19 | Sales Management | P1 | 03 | — | NOT_STARTED | Долг покупателя и оплата через контракт 02 |
| M20 | Distribution Management | P2 | 03 | — | NOT_STARTED | |
| M21 | Logistics Management | P3 | 03 | — | NOT_STARTED | |
| M22 | Fleet Management | P3 | 03 | — | NOT_STARTED | |
| M23 | Marketing Management | P3 | 03 | — | NOT_STARTED | |
| M24 | Business Intelligence | P2 | 04 | `DashboardEndpoints`, `DashboardPage` (Recharts) | PARTIAL | Только кассовые показатели |
| M25 | Local AI Analytics | P3 | 04 | — | NOT_STARTED | Ollama установлен локально, но не используется проектом (D-009) |
| M26 | Notifications | P2 | 04 | Почта только для восстановления пароля (`RecoveryMail`) | PARTIAL | Нет уведомлений внутри системы |
| M27 | Reports | P1 | все / 05 | JSON, CSV, PDF (QuestPDF), сумма прописью | PARTIAL | V8.1; нужен перезапуск сьютов |
| M28 | Security | P0 | 04 | JWT/сеансы, 2FA, CSRF-заголовок, ограничение частоты, `AccessMiddleware` | PARTIAL | `security.mjs` не перезапущен |
| M29 | Audit | P0 | 04 | `AuditEvents`, `AuditSeal`, триггеры append-only | PARTIAL | V8.1 |
| M30 | Backup & DR | P1 | 04 | AES-256-GCM, SHA-256, `FaizaDistribution.Restore` | PARTIAL | `docs/KNOWN_LIMITATIONS.md`: изолированное восстановление не подтверждено |
| M31 | Integration API | P3 | 02/05 | — | NOT_STARTED | План 02, п. 7 |
| M32 | System Administration | P2 | 04 | Пользователи, копии, настройки | PARTIAL | |

## Сквозные требования

| ID | Требование | Владелец | Статус | Доказательства |
|---|---|---|---|---|
| X-01 | Дипломный сценарий защиты доступен независимо от новых модулей | 05 | PARTIAL | `tests/e2e/workday.mjs`, `docs/DEMO_SCENARIO.md`; в V10 не перезапускались |
| X-02 | Финансовые инварианты, раздел 9 | 02, 05 | PARTIAL | Реализованы для кассы в V8.1; для новых документов — контракт `INTEGRATION_CONTRACTS.md` §5 |
| X-03 | Обновление существующей БД V8.1 → V10 без потерь | 05 | NOT_STARTED | Проверка на интеграции (D-003) |
| X-04 | CI зелёный без отключённых тестов | 04/05 | PARTIAL | `.github/workflows/verify.yml`; статус запусков не проверен: `gh` CLI не установлен (BLOCKED для проверки Actions/Issues/PR) |
| X-05 | Нет секретов в репозитории | 05 | PARTIAL | `.env` и `.runtime/` в `.gitignore`; полный скан не выполнен |
| X-06 | Версия `10.0.0-rc.N` до приёмки, `10.0.0` — после | 05 | NOT_STARTED | |
