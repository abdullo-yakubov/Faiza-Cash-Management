# Agent 02 — Initial Audit

Кассовое ядро V8.1 уже имеет проверенные unit-правила и должно оставаться неизменным. Commit `c6180bb` добавляет финансовые, банковские, treasury, debt, approval и integration компоненты. В интеграционной ветке отсутствует отдельная Agent 02 EF migration, поэтому наличие C#-кода не доказывает готовность PostgreSQL upgrade.

Проверяемые риски: уникальность миграций, согласованность ModelSnapshot, API authorization, duplicate statement import, atomic bank/cash movements и повторное проведение.
