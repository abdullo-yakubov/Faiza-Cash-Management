# Схема базы данных Faiza Cash V8.1

PostgreSQL 18, EF Core 10 (Npgsql). Время хранится в `timestamptz` (UTC); бизнес-даты документов и смен — `date` (день Душанбе). Деньги — `numeric(18,2)`.

Миграция V8.1: `20261203193258_V81SecurityApprovals`. Она создаётся `dotnet ef`, снимок модели не правился вручную. Миграция заполняет существующие строки (коды сотрудников, номера смен и переводов, почта из логина-адреса, статус старых расхождений, дата архивации неактивных касс) и создаёт триггеры. Номера проведённых документов не меняются.

## Связи

```mermaid
erDiagram
  Organizations ||--o{ Branches : ""
  Branches ||--o{ Cashboxes : "BranchId"
  Users ||--o{ CashAccess : ""
  Cashboxes ||--o{ CashAccess : ""
  Users |o--o{ Cashboxes : "ResponsibleUserId"
  Cashboxes ||--o| Openings : ""
  Cashboxes ||--o{ Shifts : ""
  Shifts ||--o{ Operations : "ShiftId"
  Cashboxes ||--o{ Operations : ""
  Operations ||--o{ Approvals : "история решений"
  Operations |o--o| Operations : "сторно"
  Transfers ||--|{ Operations : "две стороны"
  Settlements ||--o{ PaymentAllocations : ""
  Operations ||--o{ PaymentAllocations : ""
  Users ||--o{ Sessions : ""
  Sessions ||--o{ RefreshTokens : "SessionId"
  AuditEvents ||--o| AuditSeals : "хеш-цепочка"
```

## Новые таблицы

| Таблица | Столбцы | Ограничения |
|---|---|---|
| `Sessions` | `Id uuid`, `UserId`, `CreatedAt`, `LastActivityAt`, `AbsoluteExpiresAt`, `LockedAt`, `UnlockFailures`, `RevokedAt`, `RevokeReason`, `IpAddress(64)`, `UserAgent(300)`, `DeviceHash(64)` | FK Users (Restrict), индекс (UserId, RevokedAt) |
| `Approvals` | `Id`, `OperationId`, `Action`, `ActorId`, `Reason`, `Amount numeric(18,2)`, `CreatedAt` | CHECK Action ∈ submitted/approved/rejected; FK Operations, Users; триггер append-only |
| `NumberSequences` | `Scope`, `Year`, `LastNumber` | PK (Scope, Year). Выдача номера: `INSERT … ON CONFLICT DO UPDATE SET LastNumber = LastNumber + 1 RETURNING` |
| `AuditSeals` | `Seq` (PK), `EventId` (уникальный, FK AuditEvents), `PrevHash`, `Hash`, `SealedAt` | Триггер append-only, запрет TRUNCATE |

## Новые столбцы

| Таблица | Столбцы |
|---|---|
| `Users` | `Email` (уникальный, nullable), `EmployeeCode` (уникальный, EMP-000001), `CreatedAt` |
| `RefreshTokens` | `SessionId` (FK Sessions) |
| `Cashboxes` | `ResponsibleUserId` (FK Users), `ArchivedAt` |
| `Openings` | `Basis` — основание начального остатка |
| `Operations` | `RequiresApproval`, `SubmittedAt`, `ApprovedBy`, `ApprovedAt`, `RejectionReason` |
| `Shifts` | `Number` (уникальный, SHF-2026-000001), `DifferenceStatus`, `DifferenceReviewedBy`, `DifferenceReviewedAt`, `DifferenceReviewNote` |
| `Transfers` | `Number` (уникальный, TRF-2026-000001) |
| `AuditEvents` | `UserRole`, `IpAddress`, `UserAgent`, `SessionId`, `BranchId`, `CashboxId`, `ShiftId`, `Reason`, `Result`, `CorrelationId`; индексы (Entity, EntityId), UserId, CashboxId, Action |
| `Organizations` | `ApprovalThreshold`, `IdleLockMinutes` (3), `SessionAbsoluteHours` (12) |

## Ограничения целостности V8.1

| Ограничение | Правило |
|---|---|
| `CK_Operations_Status` | `draft`, `pending_approval`, `approved`, `rejected`, `posted` |
| `CK_Operations_PostingMetadata` | Номер, порядок проведения, время и автор проведения есть только у `posted` |
| `CK_Operations_Approval` | `approved` ⇒ `ApprovedBy IS NOT NULL AND ApprovedBy <> CreatedBy` (самосогласование невозможно даже прямым SQL) |
| `CK_CashShifts_DifferenceStatus` | `none`, `pending`, `approved`, `rejected` |
| `CK_AuditEvents_Result` | `success`, `denied`, `failed` |
| `CK_Organizations_Session` | Простой 1–60 мин, сеанс 1–24 ч, порог > 0 или NULL |

## Триггеры

| Триггер | Таблица | Действие |
|---|---|---|
| `audit_immutable` (V8.0) | AuditEvents | Запрет UPDATE/DELETE |
| `audit_truncate_forbidden` | AuditEvents | Запрет TRUNCATE |
| `posted_immutable` (V8.0) | Operations | Проведённый документ меняется только в `ReversalId`/`Version` и не удаляется |
| `audit_seals_append_only`, `audit_seals_truncate_forbidden` | AuditSeals | Только добавление |
| `approvals_append_only` | Approvals | Только добавление |

## Финансовая транзакция проведения

```
BEGIN ISOLATION LEVEL SERIALIZABLE
  SELECT … FROM "Operations"  WHERE Id = :id     FOR UPDATE   -- 1. документ
  SELECT … FROM "Cashboxes"   WHERE Id = :box    FOR UPDATE   -- 2. касса
  проверка доступа, статуса (draft без порога | approved), порога, даты
  SELECT … FROM "Shifts" WHERE CashboxId, Date   FOR UPDATE   -- 3. смена (должна быть open)
  остаток на дату + лимит + неотрицательность (BalanceRules)
  UPDATE "DocumentSequences" … LastNumber + 1                  -- номер ПКО/РКО-<касса>-<год>-NNNNNN
  UPDATE "Operations" SET Status='posted', DocumentNumber, PostingSeq, ShiftId, PostedAt, PostedBy
  [сторно: UPDATE исходного ReversalId; снятие погашений долгов]
  INSERT "AuditEvents" (operation_posted, роль, сеанс, касса, смена, корреляция)
COMMIT     -- при 40001/40P01 → 409 «повторите»
```

## Права прикладной роли

`deploy/provision-runtime-role.sql` выдаёт `faiza_runtime` SELECT/INSERT/UPDATE/DELETE на таблицы и отзывает UPDATE, DELETE и TRUNCATE на `AuditEvents`, `AuditSeals`, `Approvals`. Миграции выполняет `faiza_migrator` (владелец).
