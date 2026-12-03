# База данных

PostgreSQL 18, схема создаётся миграциями EF Core (14 миграций, последняя `FinanceControls`). Деньги хранятся в `numeric(18,2)`.

```mermaid
erDiagram
  Branches ||--o{ Cashboxes : "содержит"
  Currencies ||--o{ Cashboxes : "валюта"
  Cashboxes ||--o| Openings : "начальный остаток"
  Cashboxes ||--o{ Shifts : "смены"
  Cashboxes ||--o{ Operations : "документы"
  Cashboxes ||--o{ Sequences : "нумерация"
  Shifts |o--o{ Operations : "проведены в"
  Categories ||--o{ Operations : "категория"
  Counterparties |o--o{ Operations : "контрагент"
  Transfers |o--o{ Operations : "расход и приход"
  Operations |o--o| Operations : "сторно"
  Counterparties ||--o{ Settlements : "долги"
  Branches |o--o{ Settlements : "филиал"
  Users |o--o{ Settlements : "ответственный"
  Settlements ||--o{ PaymentAllocations : "погашения"
  Operations ||--o{ PaymentAllocations : "платёж"
  Users ||--o{ RepresentativeReceipts : "представитель"
  RepresentativeReceipts |o--o| Operations : "ПКО при приёме"
  Users ||--o{ CashAccess : "доступ"
  Cashboxes ||--o{ CashAccess : "касса"
  Users ||--o{ UserRoles : "роли"
  Roles ||--o{ UserRoles : ""
  Users ||--o{ RefreshTokens : "сеансы"
  Users |o--o{ AuditEvents : "автор"
```

## Гарантии на уровне базы

| Гарантия | Механизм |
|---|---|
| Журнал аудита только дополняется | Триггер `audit_immutable` |
| Проведённый документ не изменяется и не удаляется | Триггер `posted_immutable` |
| Один документ на один запрос | Уникальный индекс `(CreatedBy, RequestKey)` |
| Одна смена кассы на дату | Уникальный индекс `(CashboxId, Date)` |
| Одно сторно на документ | Уникальные индексы `ReversalOfId`, `ReversalId` |
| Оплата не больше долга | `CK_Settlements_Amounts` |
| Отменить можно только неоплаченный долг | `CK_Settlements_Status` |

Формула остатка: начальный остаток с датой не позже отчётной плюс проведённые приходы минус проведённые расходы. Сторно и обе стороны перевода являются обычными проведёнными документами.
