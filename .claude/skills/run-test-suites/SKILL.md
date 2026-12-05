---
name: run-test-suites
description: Runs Faiza Cash verification - xUnit, frontend tests and build, the PostgreSQL API suites and the browser workday - against a disposable database, and reports results. Use before claiming a change works, when asked to "run tests", or to get a baseline.
---

# Running Faiza Cash test suites

The API suites wipe the `public` schema of `faiza_<name>_test` and use `faiza_<name>_restore`. Never point them at a database that holds data someone needs.

1. **Check for other sessions.** Several Claude sessions may share this folder. Run ListAgents; if another session is busy here, ask it (SendMessage) whether it is running suites or building. The suites need port 5081 (e2e also 5183) and `.runtime/database-tests.lock`; a lock file left behind means a run is active or crashed - ask before deleting it.
2. **Pick the database.** Default is `.runtime/local.json` (`ConnectionStrings__CashDb`). To use another server set `FAIZA_TEST_DB="Host=127.0.0.1;Port=<port>;Database=faiza_<name>;Username=<user>;Password=<password>"` and, if the PostgreSQL tools are not in `C:/Program Files/PostgreSQL/18/bin`, `FAIZA_PG_BIN`. `faiza_<name>_test` and `faiza_<name>_restore` must exist. To get a private server on this Windows machine, `initdb` into the scratchpad and start `postgres -p <free port> -h 127.0.0.1`; both need `ComSpec` set to a wrapper that runs `cmd.exe /d` (see CLAUDE.md) or they report a version mismatch.
3. **Build first.** `dotnet build backend/FaizaDistribution.sln`. If the build cannot overwrite `bin/Debug`, another process runs the API from there: find it with `Get-CimInstance Win32_Process` and ask its owner instead of killing it.
4. **Run, in this order, one at a time:**
   ```bash
   dotnet test backend/tests/FaizaDistribution.UnitTests --no-build
   npm --prefix frontend test
   npm --prefix frontend run build
   node tests/integration.mjs --suite=integration
   node tests/security.mjs
   node tests/catalog.mjs
   node tests/ledger-integrity.mjs
   node tests/features.mjs
   (cd tests/e2e && npm ci) && node tests/e2e/workday.mjs
   ```
   `node tests/run-all.mjs` runs everything except e2e and stops at the first failure.
5. **On failure** read the server log the suite names (`.runtime/*-server.log`, `.runtime/e2e-failure.png` for the browser), find the cause, and rerun only that suite after fixing.
6. **Report** each suite with its pass count or exit code, and name any suite you did not run and why. `features.mjs` prints only PASS lines; its exit code is the result.
