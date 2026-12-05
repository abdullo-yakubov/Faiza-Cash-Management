# План рефакторинга (ветка `refactor/clean-code`)

Документ рабочий: отмечайте `[x]` по мере выполнения. Если сессия прервалась, продолжайте с первого невыполненного шага.

## Исходное состояние (2026-12-04)

| Проверка | Результат |
|---|---|
| `dotnet build backend/FaizaCash.sln` | 0 ошибок, 1 предупреждение (xUnit2029 в `TextsTests.cs:22`) |
| `dotnet test backend/tests/FaizaDistribution.UnitTests` | 80 из 80 |
| `npm --prefix frontend test` | 16 из 16 |
| `npm --prefix frontend run build` | успешно |
| Линтер фронтенда | отсутствует |
| `node tests/integration.mjs --suite=integration` | 48 из 48 на PostgreSQL |
| `security` / `catalog` / `ledger-integrity` / `features` / `v81` | 23 / 92 / 7 / все PASS / 19 — без ошибок |
| `v811` (новый набор из незакоммиченной работы) | **3 из 8 уже до рефакторинга** (`session_locked` в RBAC-матрице, изоляция филиалов) — исходное состояние, не регрессия |

Незакоммиченная работа V8.1, найденная в `feature/diploma-completion`, сохранена первым коммитом ветки
(`chore: snapshot uncommitted V8.1 work before refactoring`) без изменений.

### Как проверять на этой машине

Локальный сервер API (запущен вручную) держит файлы в `backend/src/FaizaDistribution.Api/bin`, поэтому сборка для проверок
идёт в отдельный каталог, а API-наборы запускаются на этой сборке:

```powershell
$a = "$env:TEMP\faiza-artifacts"
dotnet build backend/FaizaCash.sln --artifacts-path $a
dotnet test backend/tests/FaizaDistribution.UnitTests --no-build --artifacts-path $a
$env:FAIZA_API_DLL = "$a\bin\FaizaDistribution.Api\debug\FaizaDistribution.Api.dll"
node tests/integration.mjs --suite=integration   # затем security, catalog, ledger-integrity, features, v81, v811 — по одному
```

## Найденные проблемы

### Безопасность

| ID | Серьёзность | Проблема | Решение |
|---|---|---|---|
| S-1 | — | Секретов в коде, appsettings, docker-compose и истории git не найдено; `.env`, `.runtime/` в `.gitignore`; `.env.example` с пустыми значениями | Изменений не требуется |
| S-2 | — | SQL: все запросы параметризованы (`FromSqlInterpolated`, `SqlQuery`), `NpgsqlCommand` только с константным текстом | Изменений не требуется |
| S-3 | Low | `GET /api/operations/{id}/document.pdf` загружает организацию и кассу до проверки доступа к кассе | Проверять доступ сразу после загрузки документа |
| S-4 | Medium | Контейнер фронтенда (nginx) работает от root | Образ `nginx-unprivileged`, порт 8080 внутри контейнера |
| S-5 | Low | Ошибки 500 отдаются как ProblemDetails без stack trace — уже правильно | Изменений не требуется |

### Структура и чистота бэкенда

| ID | Серьёзность | Проблема | Решение |
|---|---|---|---|
| A-1 | High | Бизнес-логика, транзакции и блокировки — в лямбдах эндпоинтов (22 файла работают с `CashDb` напрямую) | Выносить сценарии в сервисы по ADR-0001, по одному сценарию за шаг |
| A-2 | High | Строки до 1700 символов: целые классы и методы в одной строке (`Models.cs`, `Contracts.cs`, `CashDb.cs`, эндпоинты) | Разложить по строкам, один тип — один файл |
| A-3 | Medium | `Program.cs` на 130 строк: регистрация БД, JWT, CORS, rate limiting, заголовков, миграций в одном месте | Extension-методы `AddInfrastructure`, `AddApiSecurity`, `UseSecurityHeaders`, `InitializeDatabaseAsync` |
| A-4 | Medium | Настройки читаются строками `Configuration["Jwt:Key"]` в разных местах, частично дублируются (Frontend:Origins — в Program.cs и RequestMiddleware) | Options pattern: `JwtOptions`, `FrontendOptions` и др. |
| A-5 | Medium | Вся конфигурация EF в одном `OnModelCreating` на 120 строк; там же — генерация технического аудита | `IEntityTypeConfiguration<T>` по файлам; аудит изменений — отдельный класс |
| A-6 | Medium | В одном файле несколько публичных типов (`Contracts.cs` — 34 записи, `Models.cs` — 26 классов, `BackupService.cs` — 6 типов и др.) | Один публичный тип — один файл |
| A-7 | Low | Магические строки статусов (`"posted"`, `"income"`) повторяются в эндпоинтах | Константы рядом с правилами (`ApprovalRules` уже частично это делает) |
| A-8 | Low | Нет `.editorconfig`, стиль форматирования не закреплён | `.editorconfig` + `dotnet format whitespace` |
| A-9 | Low | Предупреждение xUnit2029 в тестах | `Assert.DoesNotContain` |

Сознательно **не меняется**: namespace сущностей остаётся `FaizaDistribution.Domain` (не `FaizaDistribution.Domain.Entities`).
EF хранит полное имя типа в `CashDbModelSnapshot.cs`, и смена namespace дала бы «пустую» миграцию ради имени.

### EF Core и PostgreSQL

| ID | Серьёзность | Проблема | Решение |
|---|---|---|---|
| D-1 | — | Деньги `numeric(18,2)`, даты `timestamptz` (UTC), индексы на FK и полях поиска, check-ограничения, транзакции Serializable — уже сделано | Изменений не требуется |
| D-2 | Low | Часть чтений без `AsNoTracking` (например, список операций) | Добавить при выносе запросов в сервисы |

### Фронтенд (React 19, JavaScript)

| ID | Серьёзность | Проблема | Решение |
|---|---|---|---|
| F-1 | High | Нет ESLint и Prettier; строки до 2266 символов | ESLint (flat config) + Prettier, скрипты `lint`, `format`, `format:check` |
| F-2 | Medium | Структура по типам файлов (`pages/`, `components/`), а не по функциональности | Перенос в `features/<feature>/` после форматирования, если тесты позволяют |
| F-3 | — | Проект на JavaScript, не TypeScript: пункты про `tsconfig strict` и `any` не применимы | Миграция на TypeScript — новая работа, не рефакторинг |

### Docker и репозиторий

| ID | Серьёзность | Проблема | Решение |
|---|---|---|---|
| K-1 | Medium | Плавающие теги образов (`sdk:10.0`, `aspnet:10.0`, `node:22-alpine`) | Конкретные версии |
| K-2 | Low | `.dockerignore` без `.env`, тестов, документации | Дополнить |
| K-3 | Low | `.gitignore` без `.idea/` | Дополнить |

## Шаги

Каждый шаг — отдельный коммит. После каждого: `dotnet build` без новых предупреждений, юнит-тесты, тесты и сборка фронтенда;
для шагов, затрагивающих API, — интеграционные наборы на PostgreSQL.

- [x] 1. Безопасность: S-3 (проверка доступа до загрузки связанных данных)
- [x] 2. Репозиторий: `.editorconfig`, `.gitignore`, исправление A-9
- [x] 3. Domain: одна сущность — один файл, обычное форматирование (A-2, A-6)
- [x] 4. Application: DTO и интерфейсы — по одному типу на файл (A-2, A-6)
- [x] 5. EF: `IEntityTypeConfiguration<T>` для каждой сущности, аудит изменений — отдельный класс (A-5); проверка `dotnet ef migrations has-pending-model-changes`
- [x] 6. Options pattern для настроек (A-4)
- [x] 7. `Program.cs` → extension-методы (A-3)
- [ ] 8. Тонкие эндпоинты: операции (создание, изменение, удаление, сторно) → `IOperationService` (A-1)
- [ ] 9. Тонкие эндпоинты: смены → `IShiftService` (A-1)
- [ ] 10. Тонкие эндпоинты: задолженности и оплаты → `ISettlementService` (A-1)
- [ ] 11. Тонкие эндпоинты: приём денег представителя → `IReceiptService` (A-1)
- [ ] 12. Фронтенд: ESLint + Prettier, форматирование, исправление ошибок линтера (F-1)
- [ ] 13. Фронтенд: структура по функциональности (F-2)
- [ ] 14. Docker: версии образов, непривилегированный nginx, `.dockerignore` (K-1, K-2, S-4)
- [ ] 15. README: стек, запуск, переменные окружения
- [ ] 16. Финальная проверка: все тесты, `docker compose build`, `docs/REFACTORING_REPORT.md`
