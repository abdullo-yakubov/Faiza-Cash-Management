# Тестирование

`node tests/run-all.mjs` собирает проект и запускает всё, кроме браузерного сценария. Наборы очищают базы `<имя>_test` и `<имя>_restore`.

| Набор | Что проверяет |
|---|---|
| `backend/tests/FaizaDistribution.UnitTests` | Деньги, остатки, смены, сумма прописью, шифрование, 2FA |
| `frontend/tests` | Клиент API, рендеринг, контраст, полнота перевода |
| `tests/integration.mjs` | Документы, переводы, долги, расписки, отчёты, `p0-cases.mjs` |
| `tests/security.mjs` | Роли, IDOR, CSRF, сеансы |
| `tests/catalog.mjs` | Справочники и границы ввода |
| `tests/ledger-integrity.mjs` | Конкурентное проведение, откат, неизменяемость |
| `tests/features.mjs` | 2FA, отчёт по представителям, язык выгрузок, двойное восстановление |
| `tests/e2e/workday.mjs` | Сценарий защиты в Chrome на настоящих API и PostgreSQL, ширины 360–1920 |
| `tests/load-readonly.mjs` | Нагрузка на чтение |

Другая база: `FAIZA_TEST_DB="Host=127.0.0.1;Port=...;Database=faiza_имя;Username=...;Password=..."`, утилиты: `FAIZA_PG_BIN`. Перед e2e выполните `npm ci` в `tests/e2e`. Ключ `--screenshots` обновляет `docs/screenshots`.

## Нагрузка, 3 декабря 2026 года

Intel Core i7-1260P, 8 ГБ, Windows 11, Debug-сборка API, PostgreSQL 18.3 в Docker, учебные данные `seed-demo.mjs` (24 документа), 400 запросов по 20 параллельно.

| Запрос | p50 | p95 | Ошибки |
|---|---|---|---|
| `/api/dashboard` | 336 мс | 384 мс | 0 |
| `/api/reports/cashbook` | 167 мс | 210 мс | 0 |
| `/api/operations` | 197 мс | 266 мс | 0 |

Замер сделан на малом объёме данных и не подтверждает производительность на больших журналах.
