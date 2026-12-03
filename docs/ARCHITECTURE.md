# Архитектура

Модульный монолит. Правила учёта лежат в Application, хранение и интеграции в Infrastructure, HTTP в Api. Зависимости направлены к Domain.

```mermaid
flowchart LR
  U[Браузер: React 19] -->|JSON, JWT, refresh cookie| N[Nginx / Caddy]
  N --> A[Api: Minimal API, middleware]
  A --> P[Application: правила и интерфейсы]
  A --> I[Infrastructure: EF Core, LedgerService, BalanceService, BackupService, PDF]
  I --> P
  P --> D[Domain: сущности, Money]
  I --> DB[(PostgreSQL 18)]
  M[Migrator] --> DB
  I -->|pg_dump, pg_restore| R[(База _restore)]
```

| Компонент | Назначение |
|---|---|
| `IBalanceService` | Единственный источник остатков для API, панели, кассовой книги, CSV и PDF |
| `ILedgerService` | Проведение документа в транзакции Serializable, нумерация, сторно |
| `ITransferService` | Межкассовый перевод: два документа, блокировки обеих касс и смен, одна транзакция |
| `ICashboxAccess`, `BranchScope` | Доступ сотрудника к кассам и филиалам |
| `BackupService`, `BackupCrypto` | Копии, AES-256-GCM, проверка восстановления |
| `CashDb.SaveChangesAsync` | Технический аудит каждого изменения |

Новые сценарии с деньгами оформляются сервисом в Application/Infrastructure, а не кодом в эндпоинте: см. [ADR-0001](adr/0001-scenarii-vne-endpointov.md).

## Варианты использования

```mermaid
flowchart LR
  AD((Администратор)) --> a1[Филиалы, кассы, начальный остаток]
  AD --> a2[Сотрудники и доступ]
  AD --> a3[Резервные копии]
  BU((Бухгалтер)) --> b1[Документы, сторно]
  BU --> b2[Задолженности и оплаты]
  BU --> b3[Отчёты]
  KA((Кассир)) --> k1[Смена]
  KA --> k2[Приход, расход, перевод]
  KA --> k3[Приём денег представителя]
  RU((Руководитель)) --> r1[Расписки, задолженности]
  RU --> b3
  AU((Аудитор)) --> u1[Журнал и отчёты, только чтение]
```

## Вход в систему

```mermaid
sequenceDiagram
  participant B as Браузер
  participant A as API
  participant D as PostgreSQL
  B->>A: POST /api/auth/login
  A->>D: Сотрудник, счётчик неудачных попыток
  A->>A: PBKDF2 (и для неизвестного логина), код второго фактора
  A->>D: Хеш refresh-токена, запись аудита
  A-->>B: JWT на 15 минут, HttpOnly cookie на 7 дней
  B->>A: Запрос с JWT
  A->>D: Версия сеанса, активность, текущие роли, доступ к кассе
  B->>A: POST /api/auth/refresh
  A->>D: Старый токен отозван, выдан новый
  Note over A,D: Повторное использование старого токена отзывает все сеансы
```

## Проведение документа

```mermaid
sequenceDiagram
  participant A as API
  participant L as LedgerService
  participant D as PostgreSQL
  A->>L: Post(id, ожидаемая версия)
  L->>D: BEGIN SERIALIZABLE, FOR UPDATE: документ, касса, смена
  L->>L: Доступ, версия, открытая смена, лимит, остаток не меньше 0 на каждую дату
  L->>D: Номер, порядок проведения, статус posted, аудит
  L->>D: COMMIT
  Note over L,D: Любая ошибка откатывает документ, номер и аудит
```
