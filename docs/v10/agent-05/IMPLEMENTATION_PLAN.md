# Agent 05 — Implementation Plan

1. Проверить baseline и сохранить существующие кассовые инварианты.
2. Подключать только отдельные коммиты агентов в порядке 02 → 03 → 04 → 01.
3. После каждого merge выполнять build и focused tests.
4. Проверить линейность EF migrations и обновление копии V8.1.
5. Выполнить API suites, security, ledger, warehouse, banking, E2E, Docker и backup/restore.
6. Обновить requirements matrix и создать release candidate только при доказанных P0/P1.
