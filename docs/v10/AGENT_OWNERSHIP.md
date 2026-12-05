# V10.0 — владельцы модулей и файлов

Ведёт: AGENT 05 (интегратор). Дата фиксации: 04.12.2026.

## Базовая точка

| Параметр | Значение |
|---|---|
| Базовый commit | `4d0da53` (ветка `refactor/clean-code`) |
| Стабильная дипломная сборка | `4d0da53`: сборка .NET без предупреждений, xUnit 83/83, frontend 16/16, `vite build` OK (см. `agent-05/TEST_RESULTS.md`) |
| Незакоммиченные изменения в основной копии `faiza-cash` | Оформление 8.2 и `OperationService` из прошлой сессии. Владельца среди агентов V10 нет. **Не трогать.** Судьбу решает владелец репозитория (D-002) |

## Агенты, ветки, рабочие копии

| Агент | Сессия | Ветка | Worktree |
|---|---|---|---|
| AGENT 01: компания, бренд, UI/UX | claude-d3 | `feature/v10-company-ui` (заведена как `feature/v10-agent01-branding`, нужно переименовать) | `../faiza-v10-agent01` |
| AGENT 02: финансы, банк, казначейство | claude-ed | `feature/v10-finance` | `../faiza-cash-agent02` |
| AGENT 03: дистрибуция, склад, логистика, продажи, маркетинг | claude-4c | `feature/v10-distribution` (заведена как `feature/v10-agent03-distribution`, нужно переименовать) | `../faiza-v10-agent03` |
| AGENT 04: AI, BI, безопасность, инфраструктура | отдельная сессия | `feature/v10-ai-security` (заведена как `feature/v10-agent04-ai-security`, нужно переименовать) | `../faiza-v10-agent04` |
| AGENT 05: аудит, интеграция, выпуск | claude-3b | `integration/v10-final` | `../faiza-v10-integration` |

## Модули → владелец

| № | Модуль | Владелец | Примечание |
|---|---|---|---|
| 1–2 | Company, Branch Management | 01 (UI), 02 (бизнес-правила филиалов в кассе) | `Organization`, `Branch` уже существуют |
| 3 | Employee Management | 04 | Расширение `User`/ролей; кадры (HR) вне объёма, D-005 |
| 4 | Partner Management | 03 (домен), 01 (исследование и UI-шаблоны) | Расширяет `Counterparty`, а не дублирует его (D-004) |
| 5 | Manufacturer & Brand | 03 (домен), 01 (исследование) | |
| 6 | CRM | 03 | |
| 7–14 | Cash, Banking, Treasury, AR, AP, Approval, Collection, Financial Planning | 02 | |
| 15–23 | Product, Procurement, Warehouse, Inventory, Sales, Distribution, Logistics, Fleet, Marketing | 03 | |
| 24–25 | BI, Local AI Analytics | 04 | Только чтение данных через сервисы других модулей |
| 26 | Notifications | 04 | |
| 27 | Reports | владелец модуля + 05 (общий механизм `PdfReport`/`Csv`) | |
| 28–30 | Security, Audit, Backup & DR | 04 | Аудит-триггеры не ослаблять |
| 31 | Integration API | 02 (финансы v1), 05 (общий контракт) | |
| 32 | System Administration | 04 | |

## Общие файлы: изменения только по согласованию с AGENT 05

| Файл | Правило |
|---|---|
| `backend/src/FaizaDistribution.Api/Program.cs` | Не менять. Модуль подключается своим extension-методом |
| `Infrastructure/DependencyInjection.cs` | Одна строка `services.AddXxx()` на модуль |
| `Api/Controllers/ApiEndpoints.cs` (`MapCashApi`) | Одна строка `app.MapXxxApi()` на модуль |
| `Infrastructure/Persistence/CashDb.cs` | Только новые `DbSet` и `ApplyConfigurationsFromAssembly`; изменения существующих сущностей — через заявку |
| `Migrations/CashDbModelSnapshot.cs` | Только через `dotnet ef`. Руками не править |
| `frontend/src/app/App.jsx`, глобальные стили | Владелец 01; маршруты других агентов добавляются через заявку |
| `frontend/src/i18n/tg.js` | Каждый модуль заводит свой файл `tg-<module>.js` и подключает его spread-ом (как `tg-finance.js`) |
| `docker-compose*.yml`, `.github/workflows/*`, `deploy/*` | Владелец 04, согласование с 05 |
| `CLAUDE.md`, `README.md`, `docs/v10/*.md` (кроме `agent-NN/`) | Владелец 05 |

## Порядок миграций (D-003)

1. `V10Finance` (02)
2. `V10Distribution` (03)
3. `V10Security*` / `V10Notifications` (04)
4. 01 миграций не создаёт

Каждая следующая ветка перед слиянием перебазируется на `integration/v10-final` и **перегенерирует** свою миграцию через `dotnet ef`, чтобы snapshot получился линейным. Интегратор проверяет обновление существующей базы V8.1 до V10 и откат на копии.
