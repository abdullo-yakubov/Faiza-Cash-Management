# AGENT 05 — первоначальный аудит

Дата: 04.12.2026. Рабочая копия: `../faiza-v10-integration`, ветка `integration/v10-final` от `4d0da53`.

## Репозиторий

| Пункт | Факт |
|---|---|
| Remote | `origin` = `github.com/yabdullo91-netize/Faiza-Cash-Management` (в протоколе указан другой владелец — D-006) |
| `origin/main` | `6226237`; является предком базы |
| Локальная `refactor/clean-code` | `4d0da53`, на 16 коммитов впереди `origin/main`; не запушена в `origin` (удалённой ветки нет) |
| Основная копия `faiza-cash` | Незакоммиченные изменения в 22 файлах и 7 новых файлов (оформление 8.2, `OperationService`) — ничьи, не трогать (D-002) |
| Прочие ветки | `feature/diploma-completion`, `archive/*`; удалённая `claude/project-thread-r6irjy` |
| PR, Issues, Actions | **BLOCKED**: `gh` CLI не установлен. Проверить через веб или установить `gh` |

## Код (база `4d0da53`)

- Backend: Domain (26 сущностей), Application, Infrastructure, Api (23 файла эндпоинтов, ~117 маршрутов), Migrator, Restore; 16 миграций, последняя `V81SecurityApprovals`.
- Frontend: 14 страниц, React 19 + Vite, Recharts, Lucide.
- Тесты: xUnit (83), frontend node:test (16), API-сьюты `tests/*.mjs` (integration, security, catalog, ledger-integrity, features, p0, business-cases, review-cases, v81, v811), e2e в Chrome.
- CI: `.github/workflows/verify.yml`.

## Инструменты

.NET SDK 10.0.203, Node 22.22.0 — есть. `psql`/`pg_ctl` нет в PATH (путь задаётся через `FAIZA_PG_BIN`). Docker Desktop установлен. Ollama установлен. `gh` — нет.

## Исходные проверки

См. `TEST_RESULTS.md`: сборка, xUnit и frontend — зелёные. API-сьюты с БД не запускались, чтобы не конфликтовать по `.runtime/database-tests.lock` с параллельными агентами.

## Найденные расхождения в инструкциях

1. `docs/TZ.md` (V8.0) исключает склад и ERP; протокол V10 включает → D-001.
2. CHANGELOG 8.2 (незакоммиченный) заменяет Lucide на Phosphor; протокол требует Lucide → D-008.
3. Имена веток агентов не совпадают с протоколом → D-010.
4. `docs/KNOWN_LIMITATIONS.md` отмечает неподтверждённое изолированное восстановление копии — переносится в M30.
5. `docs/reports/` пуст в базе, хотя `origin/main` содержит коммит «Перенести отчёты и ТЗ в docs/reports/»: содержимое было перенесено и позднее удалено или перемещено в истории ветки. Требуется проверка до выпуска; ничего не удалять.
