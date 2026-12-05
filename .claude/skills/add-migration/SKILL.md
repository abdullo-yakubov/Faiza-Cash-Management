---
name: add-migration
description: Adds an EF Core migration to Faiza Cash safely - model change, generated migration, constraints, data safety and verification. Use whenever an entity, column, index or check constraint in CashDb changes.
---

# Adding a database migration

1. **Coordinate.** Two sessions generating migrations at once corrupt `CashDbModelSnapshot.cs`. Run ListAgents and confirm no other session is changing `backend/src/FaizaDistribution.Infrastructure` before you start.
2. **Change the model.** Entities live in `backend/src/FaizaDistribution.Domain/Entities/Models.cs`; mapping, indexes and check constraints in `CashDb.OnModelCreating` (`backend/src/FaizaDistribution.Infrastructure/Persistence/CashDb.cs`). Money columns need `HasPrecision(18,2)`. A new status value needs the check constraint updated. A new non-null column on an existing table needs a default (`HasDefaultValueSql`) or a nullable type.
3. **Generate, never hand-write:**
   ```bash
   dotnet ef migrations add <PascalCaseName> -p backend/src/FaizaDistribution.Infrastructure -s backend/src/FaizaDistribution.Infrastructure
   ```
   The Migrator project cannot be the startup project (no EF Design package).
4. **Read the generated `Up` method.** Look for dropped columns or indexes you did not intend, data loss, and constraints that existing rows would violate. Triggers and data fixes go in `migrationBuilder.Sql(...)`. Keep the `ImmutableLedger` triggers working: posted operations and `AuditEvents` must stay unchangeable.
5. **If a column is added to a financial entity,** decide whether `CashDb.SaveChangesAsync` should include it in the `data_*` audit field list, and whether `docs/DATABASE.md` needs the change.
6. **Verify:** build, then run the API suites (skill `run-test-suites`). Development and Test environments apply migrations on API start; Production needs the Migrator, so never rely on startup migration there.
