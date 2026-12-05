// Восстановление копии, отчёт по представителям, двухфакторный вход. Требует базу <имя>_restore.
import {loadConfig, pgTool, pgBin} from './support/environment.mjs';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {spawn, spawnSync} from 'node:child_process';

const cfg = loadConfig();
const working = cfg.ConnectionStrings__CashDb;
const database = suffix => working.replace(/Database=([^;]+)/, 'Database=$1' + suffix);
Object.assign(cfg, {
  ConnectionStrings__CashDb: database('_test'), ConnectionStrings__RestoreTest: database('_restore'),
  ASPNETCORE_URLS: 'http://127.0.0.1:5081', ASPNETCORE_ENVIRONMENT: 'Test', Logs__Directory: '.runtime/test-logs', Backups__Directory: '.runtime/test-backups', Backups__PostgresBin: pgBin,
  DataProtection__KeysDirectory: '.runtime/test-keys', Security__RequireTwoFactor: 'true', Backups__EncryptionKey: crypto.randomBytes(32).toString('base64'), Jwt__Issuer: 'FaizaCash', Jwt__Audience: 'FaizaCash',
  Seed__AdminLogin: 'admin', Seed__AdminPassword: crypto.randomBytes(14).toString('hex') + 'Aa1'
});
const fields = Object.fromEntries(cfg.ConnectionStrings__CashDb.split(';').map(x => x.split('=')));
assert.match(fields.Database, /^faiza_[a-z0-9]+_test$/);
function sql(statement, name = fields.Database) {
  const result = spawnSync(pgTool('psql'), ['-h', fields.Host, '-p', fields.Port || '5432', '-U', fields.Username, '-d', name, '-w', '-qtA', '-v', 'ON_ERROR_STOP=1'],
    {env: {...process.env, PGPASSWORD: fields.Password}, input: statement, encoding: 'utf8'});
  assert.equal(result.status, 0, result.stderr);
  return result.stdout.trim();
}
fs.mkdirSync('.runtime', {recursive: true});
const lock = '.runtime/database-tests.lock';
fs.closeSync(fs.openSync(lock, 'wx'));
process.on('exit', () => fs.rmSync(lock, {force: true}));
for (const dir of ['.runtime/test-keys', '.runtime/test-backups']) fs.rmSync(dir, {recursive: true, force: true});
sql('DROP SCHEMA public CASCADE; CREATE SCHEMA public;');

const base = 'http://127.0.0.1:5081';
const log = fs.openSync('.runtime/features-server.log', 'w');
let server, token;
async function start() {
  server = spawn('dotnet', [(process.env.FAIZA_API_DLL||'backend/src/FaizaDistribution.Api/bin/Debug/net10.0/FaizaDistribution.Api.dll')], {env: {...process.env, ...cfg}, stdio: ['ignore', log, log]});
  for (let i = 0; i < 120; i++) {
    try {if ((await fetch(base + '/health')).ok) return;} catch {}
    await new Promise(resolve => setTimeout(resolve, 250));
  }
  throw new Error('API startup failed; inspect .runtime/features-server.log');
}
const stop = () => new Promise(resolve => {
  if (!server || server.exitCode !== null) return resolve();
  server.once('exit', resolve);
  server.kill();
});
const request = (path, {method = 'GET', body, auth = token} = {}) => fetch(base + '/api' + path, {method,
  headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1', ...(auth ? {Authorization: 'Bearer ' + auth} : {})}, body: body ? JSON.stringify(body) : undefined});
async function expect(path, options, status = 200) {
  const response = await request(path, options), text = await response.text();
  assert.equal(response.status, status, `${path}: ${response.status} ${text}`);
  return text ? JSON.parse(text) : null;
}
async function test(name, run) {
  try {await run(); console.log('PASS ' + name);} catch (error) {console.error('FAIL ' + name + ': ' + error.message); throw error;}
}
// Независимая реализация RFC 6238 для проверки сервера.
function totp(secret, shift = 0) {
  const bits = [...secret].map(x => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(x).toString(2).padStart(5, '0')).join('');
  const key = Buffer.from(bits.match(/.{8}/g).map(x => parseInt(x, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30000) + shift));
  const hash = crypto.createHmac('sha1', key).update(counter).digest(), offset = hash.at(-1) & 15;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1e6).padStart(6, '0');
}

try {
  await start();
  const password = crypto.randomBytes(14).toString('hex') + 'Aa1', credentials = {login: 'admin', password};
  let secret, recoveryCodes;

  await test('Required second factor blocks the API until it is enabled', async () => {
    token = (await expect('/auth/login', {method: 'POST', body: {login: 'admin', password: cfg.Seed__AdminPassword}})).accessToken;
    const session = await expect('/auth/change-password', {method: 'POST', body: {oldPassword: cfg.Seed__AdminPassword, newPassword: password}});
    token = session.accessToken;
    assert.equal(session.twoFactorSetupRequired, true);
    await expect('/cashboxes', {}, 403);
    await expect('/auth/2fa/setup', {method: 'POST', body: {password: 'wrong'}}, 400);
    secret = (await expect('/auth/2fa/setup', {method: 'POST', body: {password}})).secret;
    await expect('/cashboxes', {}, 403);
    const old = token, code = totp(secret, -1);
    const result = await expect('/auth/2fa/enable', {method: 'POST', body: {code}});
    token = result.session.accessToken;
    recoveryCodes = result.recoveryCodes;
    assert.equal(recoveryCodes.length, 8);
    assert.equal(result.session.twoFactorSetupRequired, false);
    await expect('/cashboxes');
    await expect('/auth/me', {auth: old}, 401);
    const stored = sql(`SELECT "TotpSecret"||array_to_string("RecoveryCodes",',') FROM "Users" WHERE "Login"='admin'`);
    assert.ok(!stored.includes(secret) && !recoveryCodes.some(x => stored.includes(x.replaceAll('-', ''))));
  });

  await test('Login needs a code, a code or recovery code works once', async () => {
    assert.equal((await expect('/auth/login', {method: 'POST', body: credentials, auth: null}, 401)).code, 'two_factor_required');
    const wrongPassword = await expect('/auth/login', {method: 'POST', body: {...credentials, password: 'wrong', code: totp(secret)}, auth: null}, 401);
    assert.equal(wrongPassword.code, undefined);
    const code = totp(secret);
    await expect('/auth/login', {method: 'POST', body: {...credentials, code}, auth: null});
    assert.equal((await expect('/auth/login', {method: 'POST', body: {...credentials, code}, auth: null}, 401)).code, 'two_factor_invalid');
    await expect('/auth/login', {method: 'POST', body: {...credentials, code: recoveryCodes[0]}, auth: null});
    await expect('/auth/login', {method: 'POST', body: {...credentials, code: recoveryCodes[0]}, auth: null}, 401);
    assert.equal((await expect('/auth/2fa')).recoveryCodesLeft, 7);
  });

  await test('Secret survives an API restart with a persistent key directory', async () => {
    assert.ok(fs.readdirSync('.runtime/test-keys').some(x => /^key-.*\.xml$/.test(x)));
    await stop();
    await start();
    await expect('/auth/login', {method: 'POST', body: {...credentials, code: totp(secret, 1)}, auth: null});
  });

  await test('Five wrong codes lock the second factor even for a valid code', async () => {
    sql('DELETE FROM "LoginAttempts"');
    for (let i = 0; i < 5; i++) await expect('/auth/login', {method: 'POST', body: {...credentials, code: 'WRONGCODE' + i}, auth: null}, 401);
    await expect('/auth/login', {method: 'POST', body: {...credentials, code: recoveryCodes[1]}, auth: null}, 429);
    sql('DELETE FROM "LoginAttempts"');
  });

  let person, box;
  await test('Administrator resets a lost second factor, others cannot', async () => {
    await new Promise(resolve => setTimeout(resolve, 61000)); // окно ограничения запросов входа
    const login = {login: 'second', password: crypto.randomBytes(14).toString('hex') + 'Aa1'};
    person = await expect('/users', {method: 'POST', body: {...login, fullName: 'Представитель', roles: ['manager']}}, 201);
    const me = await expect('/auth/me');
    await expect(`/users/${me.id}/two-factor-reset`, {method: 'POST'}, 400);
    let auth = (await expect('/auth/login', {method: 'POST', body: login, auth: null})).accessToken;
    const changed = {login: 'second', password: login.password + 'x'};
    auth = (await expect('/auth/change-password', {method: 'POST', auth, body: {oldPassword: login.password, newPassword: changed.password}})).accessToken;
    const setup = await expect('/auth/2fa/setup', {method: 'POST', auth, body: {password: changed.password}});
    auth = (await expect('/auth/2fa/enable', {method: 'POST', auth, body: {code: totp(setup.secret)}})).session.accessToken;
    await expect(`/users/${me.id}/two-factor-reset`, {method: 'POST', auth}, 403);
    await expect('/auth/login', {method: 'POST', body: changed, auth: null}, 401);
    // V8.1: сброс требует пароль администратора и основание; 2FA обязательна для всех ролей, поэтому сотрудник подключает её заново.
    await expect(`/users/${person.id}/two-factor-reset`, {method: 'POST'}, 400);
    await expect(`/users/${person.id}/two-factor-reset`, {method: 'POST', body: {password, reason: 'Утерян телефон, личность проверена'}}, 204);
    person.auth = (await expect('/auth/login', {method: 'POST', body: changed, auth: null})).accessToken;
    await expect('/reports/representatives?from=2026-01-01&to=2026-01-02', {auth: person.auth}, 403);
    const again = await expect('/auth/2fa/setup', {method: 'POST', auth: person.auth, body: {password: changed.password}});
    person.auth = (await expect('/auth/2fa/enable', {method: 'POST', auth: person.auth, body: {code: totp(again.secret)}})).session.accessToken;
  });

  await test('Representative report follows receipt states and cashbox access', async () => {
    const currency = (await expect('/currencies'))[0];
    await expect('/cashboxes', {method: 'POST', body: {name: 'Отчёт', code: 'REP', currencyId: currency.id, balanceLimit: null}}, 201);
    box = (await expect('/cashboxes')).find(x => x.code === 'REP').id;
    await expect('/counterparties', {method: 'POST', body: {name: 'Точка', kind: 'client'}}, 204);
    const party = (await expect('/counterparties')).find(x => x.name === 'Точка').id;
    const date = new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date());
    const query = `from=${date}&to=${date}`;
    const add = async amount => (await request('/representative-receipts', {method: 'POST', body: {representativeId: person.id, counterpartyId: party, basisType: 'order', basisReference: 'A', amount, cashboxId: box, requestKey: crypto.randomUUID()}})).json();
    await add('10.25');
    const second = await add('5.50');
    await expect(`/representative-receipts/${second.id}/handover`, {method: 'POST'});
    const {items, total} = await expect('/reports/representatives?' + query);
    assert.equal(items.length, 1);
    assert.deepEqual([total.count, ...[total.collected, total.handedOver, total.accepted, total.onHand, total.awaiting].map(Number)], [2, 15.75, 5.5, 0, 10.25, 5.5]);
    assert.deepEqual((await expect('/reports/representatives?' + query, {auth: person.auth})).items, []);
    await expect(`/reports/representatives?${query}&cashboxId=${box}`, {auth: person.auth}, 403);
    await expect(`/reports/representatives?from=${date}&to=2020-01-01`, {}, 400);
    const csv = await (await request('/reports/representatives.csv?' + query)).text();
    assert.match(csv, /"Представитель";2;15\.75;5\.50;0\.00;10\.25;5\.50/);
    // Расписка получена вчера и передана сегодня: вчера деньги у представителя, сегодня только передача.
    const yesterday = new Date(Date.parse(date) - 86400000).toISOString().slice(0, 10);
    sql(`UPDATE "RepresentativeReceipts" SET "CreatedAt"="CreatedAt"-interval '1 day' WHERE "Id"=${second.id}`);
    const day = async value => {const x = (await expect(`/reports/representatives?from=${value}&to=${value}`)).total; return [x.count, ...[x.collected, x.handedOver, x.accepted, x.onHand, x.awaiting].map(Number)];};
    assert.deepEqual(await day(yesterday), [1, 5.5, 0, 0, 5.5, 0]);
    assert.deepEqual(await day(date), [1, 10.25, 5.5, 0, 10.25, 5.5]);
  });

  await test('Exports follow the interface language and stay Russian by default', async () => {
    const date = new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date()), query = `cashboxId=${box}&from=${date}&to=${date}`;
    const get = (path, language) => fetch(base + '/api' + path, {headers: {Authorization: 'Bearer ' + token, 'X-Faiza-Request': '1', ...(language ? {'X-Faiza-Language': language} : {})}});
    assert.match(await (await get('/reports/cash.csv?' + query, 'tg')).text(), /Сана;Рақам;Навъ/);
    assert.match(await (await get('/reports/cash.csv?' + query)).text(), /Дата;Номер;Тип/);
    assert.match(await (await get('/reports/cash.csv?' + query, 'xx-broken')).text(), /Дата;Номер;Тип/);
    for (const path of ['/reports/cash.pdf?' + query, `/reports/branch.pdf?branchId=1&from=${date}&to=${date}`, '/reports/transfers.pdf', '/reports/settlements.pdf']) {
      const response = await get(path, 'tg');
      if (path.includes('branch.pdf') && response.status === 403) continue; // в филиале 1 нет касс тестовой базы
      assert.equal(response.status, 200, path);
      assert.equal(Buffer.from(await response.arrayBuffer()).subarray(0, 4).toString(), '%PDF');
    }
  });

  await test('Backup is restored into the separate database, checked and removed', async () => {
    const before = sql('SELECT count(*) FROM "AuditEvents"');
    const backup = await expect('/backups', {method: 'POST'});
    const result = await expect(`/backups/${backup.id}/restore-test`, {method: 'POST'});
    // Повторное восстановление даёт тот же результат, итоги совпадают с рабочей базой.
    const again = await expect(`/backups/${backup.id}/restore-test`, {method: 'POST'});
    const backupAudit = await expect('/audit?action=backup_created');
    const restoreAudit = await expect('/audit?action=backup_restore_tested');
    assert.ok(backupAudit.items.some(x => JSON.parse(x.details).backupId === backup.id));
    assert.equal(restoreAudit.items.filter(x => JSON.parse(x.details).backupId === backup.id).length, 2);
    for (const key of ['tables', 'operations', 'auditEvents', 'totalBalance', 'migrations']) assert.equal(again[key], result[key], key);
    assert.equal(Number(result.operations), Number(sql('SELECT count(*) FROM "Operations"')));
    assert.equal(result.totalBalance, sql(`SELECT (coalesce((SELECT sum("Amount") FROM "Openings"),0)+coalesce((SELECT sum(CASE WHEN "Type"='income' THEN "Amount" ELSE -"Amount" END) FROM "Operations" WHERE "Status"='posted'),0))::numeric(18,2)`));
    assert.ok(result.tables > 10 && result.migrations > 5);
    assert.ok(result.auditEvents >= Number(before));
    assert.equal(sql("SELECT count(*) FROM pg_tables WHERE schemaname='public'", fields.Database.replace(/_test$/, '_restore')), '0');
    assert.ok(Number(sql('SELECT count(*) FROM "AuditEvents"')) > Number(before));
    await expect(`/backups/${backup.id}/restore-test`, {method: 'POST', auth: person.auth}, 403);
    const file = fs.readdirSync('.runtime/test-backups', {recursive: true}).find(x => x.includes(backup.id) && !x.endsWith('.json'));
    assert.equal(fs.readFileSync('.runtime/test-backups/' + file).subarray(0, 4).toString(), 'FZB1');
    assert.ok(!fs.readdirSync('.runtime/test-backups', {recursive: true}).some(x => x.includes('.plain')));
    const restoreEnv = {...process.env, FAIZA_BACKUP_KEY: cfg.Backups__EncryptionKey,
      FAIZA_RESTORE_DB: cfg.ConnectionStrings__RestoreTest, FAIZA_PG_BIN: pgBin};
    const restore = spawnSync('dotnet', ['backend/src/FaizaDistribution.Restore/bin/Debug/net10.0/FaizaDistribution.Restore.dll',
      '.runtime/test-backups/' + file], {env: restoreEnv, encoding: 'utf8'});
    assert.equal(restore.status, 0, restore.stderr);
    assert.equal(sql('SELECT count(*) FROM "Operations"', fields.Database.replace(/_test$/, '_restore')),
      sql('SELECT count(*) FROM "Operations"'));
    sql('DROP SCHEMA public CASCADE; CREATE SCHEMA public;', fields.Database.replace(/_test$/, '_restore'));
    fs.appendFileSync('.runtime/test-backups/' + file, 'x');
    const damaged = await request(`/backups/${backup.id}/restore-test`, {method: 'POST'});
    assert.equal(damaged.status, 409);
    assert.match((await damaged.json()).detail, /Копия повреждена/);
  });
} catch {
  process.exitCode = 1;
} finally {
  await stop();
}
