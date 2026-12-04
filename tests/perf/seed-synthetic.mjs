// Synthetic data for performance tests.
// node tests/perf/seed-synthetic.mjs <connection string of faiza_*_perf_* database> <documents>
// Refuses any database whose name does not match faiza_<name>_perf_<suffix>: it must never touch a working database.
//
// Generates over the last 180 days: 4 branches, 8 cashboxes with openings, 200 counterparties, <documents> posted
// operations with a weekly pattern and log-normal amounts (0.2% planted outliers, 0.1% planted duplicates),
// documents/20 settlements and a warehouse per branch with 500 products, lots with expiry dates and balances.
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {pgTool} from '../support/environment.mjs';

const [connection, documentsText = '10000'] = process.argv.slice(2);
assert.ok(connection, 'usage: seed-synthetic.mjs "<connection string>" <documents>');
const documents = Number(documentsText);
assert.ok(Number.isInteger(documents) && documents > 0 && documents <= 1_000_000, 'documents: 1..1000000');
const f = Object.fromEntries(connection.split(';').filter(Boolean).map(p => { const i = p.indexOf('='); return [p.slice(0, i).trim().toLowerCase(), p.slice(i + 1)]; }));
assert.match(f.database, /^faiza_[a-z0-9_]+_perf_[a-z0-9]+$/, 'database name must be faiza_<name>_perf_<suffix>');

function psql(sql) {
  const r = spawnSync(pgTool('psql'), ['-h', f.host, '-p', f.port || '5432', '-U', f.username, '-d', f.database, '-w', '-X', '-q', '-A', '-t', '-v', 'ON_ERROR_STOP=1'],
    {input: sql, env: {...process.env, PGPASSWORD: f.password ?? ''}, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024});
  assert.equal(r.status, 0, r.stderr);
  return r.stdout.trim();
}

const existing = Number(psql(`SELECT count(*) FROM "Operations" WHERE "DocumentNumber" LIKE 'SYN-%';`));
assert.equal(existing, 0, 'database already contains synthetic documents; recreate it from the template');

const started = performance.now();
psql(`
BEGIN;
SELECT setseed(0.42);
CREATE TEMP TABLE fx AS SELECT (SELECT "Id" FROM "Users" ORDER BY "Login" = 'admin' DESC LIMIT 1) AS actor,
  (current_date - 180) AS d0, (SELECT "Id" FROM "Currencies" WHERE "Code" = 'TJS') AS tjs;

INSERT INTO "Branches" ("Code","Name","City","Active")
SELECT 'SYN' || g, 'Синтетический филиал ' || g, 'Город ' || g, true FROM generate_series(1, 4 - (SELECT count(*) FROM "Branches")) g
WHERE (SELECT count(*) FROM "Branches") < 4;

INSERT INTO "Categories" ("Type","Name","Active")
SELECT t, n, true FROM (VALUES ('income','Выручка от продаж'),('income','Оплата дебиторов'),('income','Прочие поступления'),
  ('expense','Закупка товара'),('expense','Зарплата'),('expense','Аренда'),('expense','Транспорт'),('expense','Коммунальные услуги'),('expense','Прочие расходы')) v(t, n)
WHERE NOT EXISTS (SELECT 1 FROM "Categories" c WHERE c."Name" = v.n AND c."Type" = v.t);

INSERT INTO "Cashboxes" ("Code","Name","CurrencyId","Active","BranchId")
SELECT 'SYN-' || b."Id" || '-' || k, 'Касса ' || k || ' ' || b."Name", fx.tjs, true, b."Id"
FROM "Branches" b CROSS JOIN generate_series(1, 2) k CROSS JOIN fx ORDER BY b."Id", k;

CREATE TEMP TABLE boxes AS SELECT "Id", row_number() OVER (ORDER BY "Id") - 1 AS i FROM "Cashboxes" WHERE "Code" LIKE 'SYN-%';
INSERT INTO "Openings" ("CashboxId","Date","Amount","CreatedBy","Basis")
SELECT b."Id", fx.d0 - 1, 500000, fx.actor, 'synthetic' FROM boxes b CROSS JOIN fx;

INSERT INTO "Counterparties" ("Name","Kind","Active")
SELECT 'Контрагент ' || g, CASE WHEN g % 3 = 0 THEN 'supplier' ELSE 'client' END, true FROM generate_series(1, 200) g;
CREATE TEMP TABLE parties AS SELECT "Id", row_number() OVER (ORDER BY "Id") - 1 AS i FROM "Counterparties" WHERE "Name" LIKE 'Контрагент %';
CREATE TEMP TABLE cats AS SELECT "Id", "Type", "Name", row_number() OVER (PARTITION BY "Type" ORDER BY "Id") - 1 AS i FROM "Categories" WHERE "Active";

-- Operations: day of week weight (Sunday quiet), log-normal amounts, 58% income.
CREATE TEMP TABLE gen AS
SELECT n,
  (SELECT d0 FROM fx) + (floor(random() * 180))::int AS d,
  CASE WHEN random() < 0.58 THEN 'income' ELSE 'expense' END AS t,
  round(exp(6.2 + 0.9 * sqrt(-2 * ln(greatest(random(), 1e-12))) * cos(2 * pi() * random()))::numeric, 2) AS amount,
  floor(random() * 8)::int AS box, floor(random() * 200)::int AS party, random() AS r
FROM generate_series(1, ceil(${documents} * 1.2)::int) n;
DELETE FROM gen WHERE extract(dow FROM d) = 0 AND r < 0.6;
DELETE FROM gen WHERE n > (SELECT n FROM gen ORDER BY n OFFSET ${documents} - 1 LIMIT 1);
UPDATE gen SET amount = amount * 30 WHERE r > 0.998;

INSERT INTO "Operations" ("CashboxId","Date","Type","Status","Amount","Description","CategoryId","CounterpartyId",
  "PostingSeq","DocumentNumber","RequestKey","CreatedBy","PostedBy","PostedAt","CreatedAt","UpdatedAt","IsReversal","Version")
SELECT b."Id", g.d, g.t, 'posted', greatest(g.amount, 1),
  CASE WHEN g.t = 'income' THEN 'Оплата по накладной ' ELSE 'Оплата поставщику по счёту ' END || (g.n % 997),
  c."Id", p."Id", g.n, 'SYN-' || g.n, gen_random_uuid(), fx.actor, fx.actor, g.d + time '12:00', g.d + time '12:00', g.d + time '12:00', false, 1
FROM gen g JOIN boxes b ON b.i = g.box JOIN parties p ON p.i = g.party CROSS JOIN fx
JOIN LATERAL (SELECT "Id" FROM cats WHERE cats."Type" = g.t ORDER BY cats.i OFFSET (g.n % (SELECT count(*) FROM cats x WHERE x."Type" = g.t)) LIMIT 1) c ON true;

-- Planted duplicates: same cashbox, type, amount, counterparty and description one day later.
INSERT INTO "Operations" ("CashboxId","Date","Type","Status","Amount","Description","CategoryId","CounterpartyId",
  "PostingSeq","DocumentNumber","RequestKey","CreatedBy","PostedBy","PostedAt","CreatedAt","UpdatedAt","IsReversal","Version")
SELECT o."CashboxId", least(o."Date" + 1, current_date), o."Type", 'posted', o."Amount", o."Description", o."CategoryId", o."CounterpartyId",
  2000000 + o."PostingSeq", 'SYN-D' || o."PostingSeq", gen_random_uuid(), o."CreatedBy", o."PostedBy", o."PostedAt", o."CreatedAt", o."UpdatedAt", false, 1
FROM "Operations" o WHERE o."DocumentNumber" LIKE 'SYN-%' AND o."PostingSeq" % 1000 = 7;

INSERT INTO "Settlements" ("CounterpartyId","Direction","BasisType","BasisReference","TotalAmount","PaidAmount","Status","DueDate","CreatedAt","BranchId","CreatedBy","RequestKey")
SELECT p."Id", CASE WHEN s % 3 = 0 THEN 'payable' ELSE 'receivable' END, 'delivery', 'SYN-INV-' || s,
  amt, CASE WHEN s % 4 = 0 THEN amt ELSE round(amt * (s % 3) / 4, 2) END,
  CASE WHEN s % 4 = 0 THEN 'paid' WHEN s % 3 = 0 THEN 'open' ELSE 'partially_paid' END,
  current_date - 120 + (s % 160), now(), (SELECT "Id" FROM "Branches" ORDER BY "Id" OFFSET (s % 4) LIMIT 1), fx.actor, gen_random_uuid()
FROM (SELECT s, round((500 + random() * 20000)::numeric, 2) AS amt FROM generate_series(1, greatest(${documents} / 20, 10)) s) x
JOIN parties p ON p.i = x.s % 200 CROSS JOIN fx;

-- Warehouse: one per branch, 500 products, lots with expiry dates.
INSERT INTO "DistWarehouses" ("BranchId","Code","Name","Active") SELECT "Id", 'SYN-W' || "Id", 'Склад ' || "Name", true FROM "Branches";
INSERT INTO "DistWarehouseZones" ("WarehouseId","Code","Name","StorageCondition","Kind","Active")
SELECT "Id", 'Z1', 'Основная зона', 'dry', 'storage', true FROM "DistWarehouses" WHERE "Code" LIKE 'SYN-W%';
INSERT INTO "DistStorageLocations" ("WarehouseId","ZoneId","Code","Active")
SELECT z."WarehouseId", z."Id", 'A-01', true FROM "DistWarehouseZones" z JOIN "DistWarehouses" w ON w."Id" = z."WarehouseId" WHERE w."Code" LIKE 'SYN-W%';
INSERT INTO "DistProducts" ("Sku","Name","BaseUnit","StorageCondition","ShelfLifeDays","MinStock","WeightKg","TrackLots","Active","CreatedAt")
SELECT 'SYN-' || g, 'Товар ' || g, 'pcs', 'dry', 180, (g % 50) + 10, 1, true, true, now() FROM generate_series(1, 500) g;
INSERT INTO "DistStockLots" ("ProductId","LotNumber","ProductionDate","ExpiryDate","ReceivedAt")
SELECT p."Id", 'L' || k, current_date - 90, current_date + (((p."Id" * 7 + k * 13) % 200)::int - 10), now()
FROM "DistProducts" p CROSS JOIN generate_series(1, 2) k WHERE p."Sku" LIKE 'SYN-%';
INSERT INTO "DistStockBalances" ("WarehouseId","LocationId","ProductId","LotId","State","OnHand","Reserved")
SELECT l2."WarehouseId", l2."Id", lot."ProductId", lot."Id", 'available', (lot."Id" * 37) % 120, 0
FROM "DistStockLots" lot JOIN "DistProducts" p ON p."Id" = lot."ProductId" AND p."Sku" LIKE 'SYN-%'
JOIN "DistStorageLocations" l2 ON l2."Code" = 'A-01' AND l2."WarehouseId" = (SELECT "Id" FROM "DistWarehouses" WHERE "Code" LIKE 'SYN-W%' ORDER BY "Id" OFFSET (lot."Id" % 4) LIMIT 1);
COMMIT;
ANALYZE;
`);
const counts = psql(`SELECT json_build_object('operations', (SELECT count(*) FROM "Operations"), 'settlements', (SELECT count(*) FROM "Settlements"),
  'cashboxes', (SELECT count(*) FROM "Cashboxes"), 'products', (SELECT count(*) FROM "DistProducts"), 'balances', (SELECT count(*) FROM "DistStockBalances"));`);
console.log(JSON.stringify({database: f.database, requested: documents, seconds: +((performance.now() - started) / 1000).toFixed(1), ...JSON.parse(counts)}));
