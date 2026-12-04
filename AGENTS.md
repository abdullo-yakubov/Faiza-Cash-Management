# FAIZA Distribution Company 10.0.0

Рабочая ветка интеграции — `integration/v10-final-enterprise`. Контекст проекта и настройки среды описаны в [CLAUDE.md](CLAUDE.md), состояние приёмки — в [FINAL_READINESS_REPORT.md](docs/v10/FINAL_READINESS_REPORT.md).

- Сборка backend: `dotnet build backend/FaizaDistribution.sln -c Release`.
- Тесты backend: `dotnet test backend/FaizaDistribution.sln -c Release`.
- Frontend: `npm --prefix frontend ci`, `npm --prefix frontend test`, `npm --prefix frontend run build`.
- Запускайте API-сценарии последовательно на отдельном стенде. Несколько наборов пересоздают схему `public` в базе с суффиксом `_test`. Восстановление проверяется на отдельной базе с суффиксом `_restore`.
- Для новых операций используйте имеющиеся серверные правила и проверку филиала. Новые строки интерфейса добавляйте в словари `tg` и `en`.
- Общий Git хранится в `faiza-cash/.git`. Локальные настройки и копии лежат вне Git или игнорируются. Удаление рабочих копий требует приёмки и разрешения владельца.
