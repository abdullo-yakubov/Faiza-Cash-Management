# V10.1 — что осталось не сделано и как доделать

Дата: 5 декабря 2026. Версия 10.1.0. Что реализовано — [IMPLEMENTATION_AUDIT.md](IMPLEMENTATION_AUDIT.md), итог выпуска — [FINAL_V10_1_RELEASE_REPORT.md](../FINAL_V10_1_RELEASE_REPORT.md).

## Закрыто в V10.1 (было в этом файле для 10.0.0)

| # | Пункт | Как закрыт |
|---|---|---|
| 1 | Миграция CRM — блокер | `V10PartnerInteractions`; `has-pending-model-changes` → «No changes» |
| 2 | M06 CRM — тесты | `tests/v101.mjs`, 5 тестов; M06 → VERIFIED |
| 3 | M31 Integration API | Тесты (6), ограничение частоты, фильтр `from`, `docs/INTEGRATION_API.md`; M31 → VERIFIED |
| 4 | Роли ERP и матрица прав | Роли `storekeeper`, `sales_rep`, `logistician`, `marketer`, изоляция `erp_scope`, `docs/v10/RBAC_MATRIX.md`, тесты (5) |
| 5 | Удалённые `docs/v8.1`, `docs/v9` | Восстановлены из `93805ef`, ссылка в `INTEGRATION_CONTRACTS.md` исправлена |
| 6 | M14 сценарное планирование | `BudgetScenario`, API, вкладка «Сценарии», xUnit + v101; M14 → VERIFIED |
| 7 | M25 — проверка ответов модели | Тесты с подменным Ollama (5); решение по ML.NET — D-017 |
| 8 | Почта (v811) | Прогнан с Mailpit: 8/8, по пути исправлены 2 дефекта и 3 устаревших теста |
| 9 | `CLAUDE.md` ссылался на ТЗ V8.0 | Исправлено |

## Осталось

| # | Что | Почему не сделано | Как доделать |
|---|---|---|---|
| 1 | Реальная модель Ollama (M25 остаётся PARTIAL) | Ollama на машине не установлена | `winget install Ollama.Ollama` → `ollama pull qwen2.5:1.5b-instruct` → `Assistant__OllamaUrl=http://127.0.0.1:11434` → задать 15 вопросов из `tests/v101.mjs` в интерфейсе «Аналитика»; убедиться, что `generatedBy` = `ollama:…`, а числа совпадают с фактами |
| 2 | Docker: сборка образов | Docker Desktop не выходит в интернет (нет HTTPS-прокси до `mcr.microsoft.com`), хотя с хоста реестр доступен | Настроить прокси в Docker Desktop (Settings → Resources → Proxies) или сеть, затем `docker compose build && docker compose up -d`, проверить `http://localhost:8085` и `http://localhost:5085/health`. `docker compose config` проходит |
| 3 | GitHub Actions на итоговом коммите | Проверка после push | `gh run list --limit 1` и `gh run watch` |
| 4 | Демо-данные в локальной рабочей базе | Первый вход администратора меняет его пароль — это действие оставлено владельцу | Войти `admin` с паролем из `Seed__AdminPassword` (`.runtime/local.json`), сменить пароль, затем `FAIZA_DEMO=1 FAIZA_API=http://127.0.0.1:5090 FAIZA_ADMIN_PASSWORD=<новый> node scripts/seed-demo-v81.mjs` |
| 5 | Изоляция CRM по филиалам | Контрагенты — справочник всей организации (D-018) | Если нужна изоляция: добавить `BranchId` в `PartnerProfile` и фильтр в `CrmEndpoints.cs` |
| 6 | Вычитка таджикского перевода носителем языка | Не выполнялась | Вычитка `frontend/src/i18n/tg*.js` и `Application/Services/Texts.cs` |
| 7 | Замеры 10k/50k/100k на версии 10.1 | Не перезапускались; есть замеры V10.0 | `node tests/perf/seed-synthetic.mjs`, затем `node tests/perf/api-benchmark.mjs` на целевом сервере |
| 8 | Обновление копии рабочей базы компании, приёмка сотрудниками | Нужны данные и люди компании | См. раздел «Перед пилотным внедрением» в `FINAL_V10_1_RELEASE_REPORT.md` |
