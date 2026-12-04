# V10 integration plan

1. Preserve V8.1 cash invariants.
2. Integrate Agent 02, then Agent 03, Agent 04 and Agent 01 as separate commits.
3. After each merge run build and focused tests.
4. Verify EF migration order and replay V8.1 → V10 on a database copy.
5. Run API, security, ledger, warehouse, banking, E2E, Docker and backup checks.
6. Update the requirements matrix only with evidence.

Current checkpoint: Agents 01, 02, 03 and 04 are integrated. Agent 04 focused analytics/assistant checks pass; full PostgreSQL, security, infrastructure and E2E validation remains pending.
