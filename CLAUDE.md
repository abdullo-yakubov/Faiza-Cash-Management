# CLAUDE.md

Для V10 действуют [AGENTS.md](AGENTS.md), [ТЗ V10](docs/v10/MASTER_TECHNICAL_SPECIFICATION.md) и [отчёт приёмки](docs/v10/FINAL_READINESS_REPORT.md). Проекты, сборки и пространства имён — `FaizaDistribution.*`. Идентификаторы `FaizaCash` в Data Protection, JWT и томах Compose сохранены для совместимости (README, раздел «Совместимость»). Единые команды: `npm run setup | dev | stop | build | test:all | verify`.

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

FAIZA Distribution Company (Enterprise Management System, v10.0.0, formerly Faiza Cash) is a diploma project: cash, finance and distribution management for ООО «Фаиза» (Tajikistan, currency TJS, time zone Asia/Dushanbe). The user communicates in Russian; the UI is Russian with a Tajik translation. Current requirements are in `docs/v10/MASTER_TECHNICAL_SPECIFICATION.md`; `docs/TZ.md` (V8.0), `docs/v8.1/` and `docs/v9/` are historical. README, architecture, security matrix and testing notes are in `README.md` and `docs/`.

## Commands

All commands run from the repository root. Requires .NET SDK 10.0.203 (`backend/global.json`), Node 22, and PostgreSQL 18 client tools.

```bash
dotnet build backend/FaizaDistribution.sln
dotnet test backend/tests/FaizaDistribution.UnitTests --filter "FullyQualifiedName~MoneyWordsTests"   # one xUnit class
npm --prefix frontend ci && npm --prefix frontend test && npm --prefix frontend run build
node --test frontend/tests/i18n.test.js        # one frontend test file (run from frontend/ for relative paths: cd frontend && node --test tests/i18n.test.js)
node tests/run-all.mjs                          # build + xUnit + frontend + every API suite (not e2e)
node tests/integration.mjs --suite=integration  # one API suite; others: security.mjs catalog.mjs ledger-integrity.mjs features.mjs
(cd tests/e2e && npm ci) && node tests/e2e/workday.mjs [--screenshots]   # browser workday in installed Chrome
dotnet ef migrations add <Name> -p backend/src/FaizaDistribution.Infrastructure -s backend/src/FaizaDistribution.Infrastructure
node scripts/run-local.mjs                      # API on :5080 with .runtime/local.json; then npm --prefix frontend run dev
docker compose up --build                       # UI :8085, API :5085 (needs .env from .env.example)
```

API suites (`tests/*.mjs`) build nothing: run `dotnet build` first. They start the API DLL from `backend/src/FaizaDistribution.Api/bin/Debug/net10.0` on port 5081 (e2e also uses Vite on 5183), **drop and recreate the `public` schema of `<db>_test`** and use `<db>_restore`, and share `.runtime/database-tests.lock`, so run them one at a time. The database comes from `.runtime/local.json` (created by `scripts/configure-local.mjs`) or from `FAIZA_TEST_DB="Host=...;Port=...;Database=faiza_<name>;Username=...;Password=..."`; `FAIZA_PG_BIN` points at the PostgreSQL bin directory (`tests/support/environment.mjs`). The database name must match `faiza_<name>`, and `faiza_<name>_test` / `faiza_<name>_restore` must already exist.

## Architecture

Backend layers (`backend/src`): **Domain** (entities in `Entities/`, one class per file, namespace `FaizaDistribution.Domain`; `Money`), **Application** (DTO records in `DTOs/`, one record per file, interfaces, pure rules `BalanceRules`/`ShiftRules`/`SettlementRules`/`ReversalRules`, `Texts` for PDF/CSV localisation, `MoneyWords`), **Infrastructure** (`CashDb` EF Core context, migrations, `LedgerService`, `BalanceService`, `BackupService`/`BackupCrypto`, `PdfReport` on QuestPDF, identity/2FA), **Api** (Minimal API), **Migrator** (applies migrations in production).

- **Endpoints** are partial methods of one static class `ApiEndpoints`, one file per area in `Api/Controllers/*Endpoints.cs`, wired in `MapCashApi` (`ApiEndpoints.cs`). A few areas (`ReportEndpoints`, `AuditEndpoints`, `DirectoryEndpoints`, `RecoveryEndpoints`) are separate extension classes. Errors are thrown as `BusinessException(message, status)` and turned into ProblemDetails by `Middleware/RequestMiddleware.cs`, which also maps PostgreSQL serialization (40001/40P01) and unique (23505) errors to 409. Error texts are Russian and are shown to users as-is; the frontend translates them with `t(p.detail)`.
- **Money**: `decimal` / `numeric(18,2)`; JSON serializes decimals as strings (`DecimalStringConverter`), so tests compare `'100.10'`. Validate amounts with `Money.IsValid` (document amounts > 0) or `Money.IsValidBalance` (balances may be 0).
- **Balances**: always use `IBalanceService`; never re-sum operations in an endpoint. The period convention: `Opening` includes a cashbox opening dated on or before `from`, `Activations` are openings dated inside the period, `Closing = Opening + Activation + Income - Expense`. Reports insert activations as `ReportLine` with `Type = "opening"`.
- **Posting** (`LedgerService.PostWithinTransaction`) runs in a Serializable transaction and locks rows in a fixed order: operation, cashbox, shift. Shift open/close, transfers and receipt acceptance follow the same cashbox-then-shift order (`LockCashbox`). A document posts only into an open shift for its date; a shift opens only with the exact start-of-day balance; closing with a difference requires a note.
- **Immutability is enforced in the database**: triggers forbid changing posted operations and any update/delete of `AuditEvents` (migration `ImmutableLedger`). Corrections are reversals (сторно); transfer sides cannot be reversed separately. Every `SaveChangesAsync` also writes generic `data_*` audit rows (`CashDb.SaveChangesAsync`); business events are added explicitly with `Audit.Add` and need a readable name in `AuditEndpoints.Actions`.
- **Idempotency**: create requests carry a `RequestKey` that is unique per author (`CreatedBy, RequestKey`). A repeated identical request returns the saved row; the same key with a different payload returns 409. Responses never echo the key.
- **Access**: roles are `admin, accountant, cashier, manager, auditor`. Cashbox access is per user (`CashAccess`, `ICashboxAccess.Require/AllowedCashboxes`); admin sees everything. Branch visibility derives from assigned cashboxes (`Authorization/BranchScope.cs`); settlements with `BranchId = null` belong to the whole organisation. `AccessMiddleware` re-checks session version and roles on every request and blocks users who must change password or set up 2FA.
- **Migrations**: development and Test environments migrate on API start; Production refuses to start with pending migrations (run Migrator). Generate migrations with `dotnet ef` so `CashDbModelSnapshot.cs` stays consistent; never hand-edit the snapshot.

Frontend (`frontend/src`, React 19 + Vite, plain JSX): `app/App.jsx` holds the shell, navigation, hash routing (`hooks/useRoute.js`, `utils/route.js`), shared reference data and most modals (`components/OperationDialog.jsx`); pages in `pages/`. `services/api.js` adds the bearer token, `X-Faiza-Request` (CSRF guard) and `X-Faiza-Language`, and refreshes the session cookie on 401. Amounts stay strings end to end (`utils/format.js`: `money`, `normalizeAmount`, BigInt sums). Dates use Dushanbe time (`today()`).

## Conventions that tests enforce

- Every Russian UI string must be wrapped in `t('...')` and have a Tajik entry in `frontend/src/i18n/tg.js` (or `tg-finance.js`, spread into it); `frontend/tests/i18n.test.js` fails on unwrapped Cyrillic or missing keys.
- Every `T("...")` string in `PdfReport.cs`, `ReportEndpoints.cs`, `RepresentativeReportEndpoints.cs` and `ShiftReportEndpoints.cs` needs a Tajik entry in `Application/Services/Texts.cs` (`TextsTests`).
- CSV cells go through `ReportEndpoints.Cell` / `Csv.File` (formula-injection guard); exports are capped at 10 000 rows (413).
- Backend files mix LF and CRLF line endings; keep each file's existing style.

## Local environment notes

- `.runtime/` and `.env` hold local credentials and are git-ignored; do not print or commit them.
- On this Windows machine `HKLM\...\Command Processor\AutoRun` runs `chcp 1251`, which breaks `initdb`/`postgres` version detection. Start them with `ComSpec` pointing at a wrapper that runs `cmd.exe /d` for that process only; do not change the registry.
- The repository folder is owned by another Windows account, so plain `git` refuses with "dubious ownership". Ask the user before working around it.
- Several Claude sessions may work in this folder at once. Check with ListAgents/SendMessage before editing shared files, running the database suites or generating a migration.
