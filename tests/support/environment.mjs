// Настройки тестов. По умолчанию .runtime/local.json, для CI и отдельного кластера — переменные окружения.
import fs from 'node:fs';
import path from 'node:path';

const windows = process.platform === 'win32';
export const pgBin = process.env.FAIZA_PG_BIN || (windows ? 'C:/Program Files/PostgreSQL/18/bin' : '');
export const pgTool = name => pgBin ? path.join(pgBin, name + (windows ? '.exe' : '')) : name;

export function loadConfig() {
  const config = process.env.FAIZA_TEST_DB
    ? {ConnectionStrings__CashDb: process.env.FAIZA_TEST_DB, Jwt__Key: 'test-only-key-'.repeat(5), Seed__AdminLogin: 'admin'}
    : JSON.parse(fs.readFileSync('.runtime/local.json', 'utf8'));
  const fields = Object.fromEntries(config.ConnectionStrings__CashDb.split(';').filter(Boolean).map(part => {
    const at = part.indexOf('=');
    return [part.slice(0, at).trim().toLowerCase(), part.slice(at + 1)];
  }));
  // Часть наборов вызывает psql без -p, порт передаётся через окружение.
  process.env.PGPORT = fields.port || '5432';
  return config;
}
