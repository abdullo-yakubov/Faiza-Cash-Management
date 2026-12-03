# Развёртывание

## Демонстрация в Docker

1. Скопируйте `.env.example` в `.env`, задайте `POSTGRES_PASSWORD`, `JWT__KEY`, `SEED__ADMINPASSWORD`, `BACKUP_ENCRYPTION_KEY`.
2. `docker compose up --build -d`
3. Интерфейс: http://localhost:8085, API: http://localhost:5085/health

Данные лежат в томе `postgres-data-v2`. `docker compose down -v` удаляет их вместе с ключами и копиями. Если том создан версией из веток `archive/*`, её миграции отличаются: используйте новое имя проекта (`docker compose -p faiza-demo up`), а не удаляйте старый том.

## Локально на Windows

См. раздел «Локальный запуск на Windows» в [README](../README.md).

## Рабочий контур

`docker-compose.production.yml`: отдельный Migrator, роль PostgreSQL с ограниченными правами, Caddy с TLS, обязательные Secure cookie, доверенный прокси и ключ шифрования копий. Рабочий контур не проверялся на реальном домене: перед вводом нужны TLS, регламент копий и согласование с организацией.
