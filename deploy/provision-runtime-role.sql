\getenv runtime_password FAIZA_RUNTIME_DB_PASSWORD

SELECT format('CREATE ROLE faiza_runtime LOGIN PASSWORD %L', :'runtime_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='faiza_runtime')
\gexec

ALTER ROLE faiza_runtime WITH LOGIN PASSWORD :'runtime_password';
GRANT CONNECT ON DATABASE faiza_cash TO faiza_runtime;
GRANT USAGE ON SCHEMA public TO faiza_runtime;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO faiza_runtime;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO faiza_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE faiza_migrator IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO faiza_runtime;
ALTER DEFAULT PRIVILEGES FOR ROLE faiza_migrator IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO faiza_runtime;

-- Журнал аудита, звенья его хеш-цепочки и история согласований только дополняются (V8.1).
-- Помимо триггеров, прикладная роль лишена права изменять и удалять эти строки.
REVOKE UPDATE, DELETE, TRUNCATE ON "AuditEvents", "AuditSeals", "Approvals" FROM faiza_runtime;

-- Отдельная база для проверки копий. Рабочая база роли faiza_runtime не принадлежит.
SELECT 'CREATE DATABASE faiza_cash_restore OWNER faiza_runtime'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname='faiza_cash_restore')
\gexec
REVOKE CONNECT ON DATABASE faiza_cash_restore FROM PUBLIC;
