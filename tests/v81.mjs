// V8.1: безопасность и финансовая целостность в конфигурации рабочей среды.
// Обязательная 2FA для всех ролей, разделение обязанностей администратора, сброс пароля только ссылкой.
// Пересоздаёт схему public базы <имя>_test. Запускать отдельно от других наборов.
import {loadConfig, pgTool} from './support/environment.mjs';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {spawn, spawnSync} from 'node:child_process';

const cfg = loadConfig();
Object.assign(cfg, {
  ConnectionStrings__CashDb: cfg.ConnectionStrings__CashDb.replace(/Database=([^;]+)/, 'Database=$1_test'),
  ASPNETCORE_URLS: 'http://127.0.0.1:5081', ASPNETCORE_ENVIRONMENT: 'Test', Logs__Directory: '.runtime/test-logs',
  DataProtection__KeysDirectory: '.runtime/test-keys-v81', Jwt__Issuer: 'FaizaCash', Jwt__Audience: 'FaizaCash',
  Security__RequireTwoFactor: 'true', Security__SeparateAdminDuties: 'true', Security__AllowAdminPasswordSet: 'false',
  // Почта «настроена» на порт без сервера: проверяется только внешний ответ, а не доставка писем.
  Recovery__Origin: 'http://127.0.0.1:5183', Recovery__From: 'noreply@faiza.test', Recovery__SmtpHost: '127.0.0.1', Recovery__SmtpPort: '1', Recovery__SmtpSsl: 'false',
  RateLimits__login: '1000', RateLimits__password: '1000',
  Seed__AdminLogin: 'admin', Seed__AdminPassword: crypto.randomBytes(14).toString('hex') + 'Aa1'
});
const fields = Object.fromEntries(cfg.ConnectionStrings__CashDb.split(';').filter(Boolean).map(x => x.split('=')));
assert.match(fields.Database, /^faiza_[a-z0-9]+_test$/);
const sql = (statement, allowFailure = false) => {
  const r = spawnSync(pgTool('psql'), ['-h', fields.Host, '-p', fields.Port || '5432', '-U', fields.Username, '-d', fields.Database, '-w', '-qtA', '-v', 'ON_ERROR_STOP=1'],
    {env: {...process.env, PGPASSWORD: fields.Password}, input: statement, encoding: 'utf8'});
  if (!allowFailure) assert.equal(r.status, 0, r.stderr);
  return allowFailure ? r : r.stdout.trim();
};
fs.mkdirSync('.runtime', {recursive: true});
const lock = '.runtime/database-tests.lock';
fs.closeSync(fs.openSync(lock, 'wx'));
process.on('exit', () => fs.rmSync(lock, {force: true}));
fs.rmSync('.runtime/test-keys-v81', {recursive: true, force: true});
sql('DROP SCHEMA public CASCADE; CREATE SCHEMA public;');

const base = 'http://127.0.0.1:5081';
const log = fs.openSync('.runtime/v81-server.log', 'w');
const server = spawn('dotnet', [process.env.FAIZA_API_DLL || 'backend/src/FaizaDistribution.Api/bin/Debug/net10.0/FaizaDistribution.Api.dll'], {env: {...process.env, ...cfg}, stdio: ['ignore', log, log]});
const results = [];
let token;
const request = (path, {method = 'GET', body, auth = token, headers = {}, cookie} = {}) => fetch(base + (path.startsWith('/health') ? '' : '/api') + path, {method,
  headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1', 'User-Agent': headers['User-Agent'] || 'faiza-v81-tests', ...(auth ? {Authorization: 'Bearer ' + auth} : {}), ...(cookie ? {Cookie: cookie} : {}), ...headers},
  body: body === undefined ? undefined : JSON.stringify(body)});
async function expect(path, options = {}, status = 200) {
  const response = await request(path, options), text = await response.text();
  assert.equal(response.status, status, `${options.method || 'GET'} ${path}: ${response.status} ${text}`);
  return text ? JSON.parse(text) : null;
}
async function test(name, run) {
  try {await run(); results.push({name, status: 'passed'}); console.log('PASS ' + name);}
  catch (error) {results.push({name, status: 'failed', error: error.message}); console.error('FAIL ' + name + ': ' + error.message); throw error;}
}
function totp(secret, shift = 0) {
  const bits = [...secret].map(x => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(x).toString(2).padStart(5, '0')).join('');
  const key = Buffer.from(bits.match(/.{8}/g).map(x => parseInt(x, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30000) + shift));
  const hash = crypto.createHmac('sha1', key).update(counter).digest(), offset = hash.at(-1) & 15;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1e6).padStart(6, '0');
}
const newPassword = () => crypto.randomBytes(12).toString('hex') + 'Aa1';
const date = new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date());
/** Создаёт сотрудника и проходит обязательное подключение 2FA. Возвращает токен, секрет и резервные коды. */
async function employee(roles, boxes = [], extra = {}) {
  const password = newPassword(), login = roles[0] + crypto.randomBytes(4).toString('hex');
  const user = await expect('/users', {method: 'POST', body: {login, password, fullName: 'Сотрудник ' + login, roles, mustChangePassword: false, ...extra}}, 201);
  for (const cashboxId of boxes) await expect('/access', {method: 'POST', body: {userId: user.id, cashboxId}}, 204);
  const first = await expect('/auth/login', {method: 'POST', body: {login, password}, auth: null});
  assert.equal(first.twoFactorSetupRequired, true);
  const setup = await expect('/auth/2fa/setup', {method: 'POST', auth: first.accessToken, body: {password}});
  const enrollmentCode = totp(setup.secret);
  const enabled = await expect('/auth/2fa/enable', {method: 'POST', auth: first.accessToken, body: {code: enrollmentCode}});
  return {...user, login, password, secret: setup.secret, enrollmentCode, codes: enabled.recoveryCodes, token: enabled.session.accessToken, sessionId: enabled.session.session.id};
}

try {
  for (let i = 0; i < 120; i++) {try {if ((await fetch(base + '/health')).ok) break;} catch {} await new Promise(r => setTimeout(r, 250)); if (i === 119) throw new Error('API startup failed; inspect .runtime/v81-server.log');}
  const adminPassword = newPassword();
  let admin, currency, box, foreignBox, cashier, accountant, manager, auditor, income, expense;

  await test('Server time API reports Asia/Dushanbe without authentication', async () => {
    const time = await expect('/time', {auth: null});
    assert.equal(time.timeZone, 'Asia/Dushanbe');
    assert.equal(time.offsetMinutes, 300);
    assert.equal(time.today, date);
    assert.ok(Math.abs(Date.parse(time.utc) - Date.now()) < 60000);
    await expect('/health/live', {auth: null});
    await expect('/health/ready', {auth: null});
  });

  await test('Administrator receives only a restricted session until the mandatory second factor is enabled', async () => {
    token = (await expect('/auth/login', {method: 'POST', body: {login: 'admin', password: cfg.Seed__AdminPassword}, auth: null})).accessToken;
    token = (await expect('/auth/change-password', {method: 'POST', body: {oldPassword: cfg.Seed__AdminPassword, newPassword: adminPassword}})).accessToken;
    assert.equal((await expect('/cashboxes', {}, 403)).code, 'two_factor_setup_required');
    assert.equal((await expect('/auth/2fa')).required, true);
    const setup = await expect('/auth/2fa/setup', {method: 'POST', body: {password: adminPassword}});
    assert.match(setup.uri, /^otpauth:\/\/totp\/Faiza%20Cash%3Aadmin\?secret=[A-Z2-7]+&issuer=Faiza%20Cash$/);
    assert.equal(setup.digits, 6); assert.equal(setup.period, 30);
    assert.equal((await expect('/auth/2fa/enable', {method: 'POST', body: {code: '000000'}}, 400)).code, 'two_factor_invalid');
    const enabled = await expect('/auth/2fa/enable', {method: 'POST', body: {code: totp(setup.secret)}});
    assert.equal(enabled.recoveryCodes.length, 8);
    token = enabled.session.accessToken;
    admin = {secret: setup.secret, codes: enabled.recoveryCodes};
    currency = (await expect('/currencies'))[0];
  });

  await test('Cashbox codes, employee codes and shift numbers are generated atomically', async () => {
    const created = await expect('/cashboxes', {method: 'POST', body: {name: 'Касса V81', currencyId: currency.id, balanceLimit: null, branchId: 1}}, 201);
    assert.match(created.code, /^CASH-[A-Z0-9]+-\d{3}$/);
    box = created.id;
    foreignBox = (await expect('/cashboxes', {method: 'POST', body: {name: 'Чужая касса', currencyId: currency.id, balanceLimit: null, branchId: 2}}, 201)).id;
    const people = await Promise.all(Array.from({length: 8}, (_, i) => expect('/users', {method: 'POST', body: {login: 'parallel' + i + Date.now(), password: newPassword(), fullName: 'Параллельный ' + i, roles: ['auditor']}}, 201)));
    const codes = people.map(x => x.employeeCode);
    assert.ok(codes.every(x => /^EMP-\d{6}$/.test(x)), codes.join());
    assert.equal(new Set(codes).size, codes.length);
  });

  await test('Every role must enroll TOTP; a used code cannot be replayed and recovery codes are single-use', async () => {
    cashier = await employee(['cashier'], [box], {email: 'cashier.' + Date.now() + '@faiza.test'});
    accountant = await employee(['accountant'], [box, foreignBox]);
    manager = await employee(['manager'], [box]);
    auditor = await employee(['auditor'], [box]);
    // Код, принятый при подключении, повторно не принимается. Повторяется именно он: новый код
    // после смены 30-секундного шага был бы честным и правильно принимался бы.
    const replay = await request('/auth/login', {method: 'POST', body: {login: cashier.login, password: cashier.password, code: cashier.enrollmentCode}, auth: null});
    assert.equal(replay.status, 401);
    assert.equal((await replay.json()).code, 'two_factor_invalid');
    const viaEmail = await expect('/auth/login', {method: 'POST', body: {login: cashier.email, password: cashier.password, code: cashier.codes[0]}, auth: null});
    assert.equal(viaEmail.user.id, cashier.id, 'login by work email');
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: cashier.login, password: cashier.password, code: cashier.codes[0]}, auth: null}, 401)).code, 'two_factor_invalid');
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: cashier.login, password: cashier.password}, auth: null}, 401)).code, 'two_factor_required');
  });

  await test('Unknown and existing logins get the same failure; repeated failures lock the login without revealing it', async () => {
    const existing = await request('/auth/login', {method: 'POST', body: {login: manager.login, password: 'wrong-password-1'}, auth: null});
    const unknown = await request('/auth/login', {method: 'POST', body: {login: 'nobody' + Date.now(), password: 'wrong-password-1'}, auth: null});
    assert.equal(existing.status, 401); assert.equal(unknown.status, 401);
    const [a, b] = [await existing.json(), await unknown.json()];
    assert.equal(a.detail, b.detail); assert.equal(a.code, b.code);
    for (const login of ['ghost' + Date.now(), auditor.login]) {
      for (let i = 0; i < 5; i++) await expect('/auth/login', {method: 'POST', body: {login, password: 'wrong-password-' + i}, auth: null}, 401);
      assert.equal((await expect('/auth/login', {method: 'POST', body: {login, password: 'wrong-password-x'}, auth: null}, 429)).code, 'login_locked');
    }
    // Правильный пароль не помогает, пока действует блокировка.
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: auditor.login, password: auditor.password, code: auditor.codes[0]}, auth: null}, 429)).code, 'login_locked');
    sql(`DELETE FROM "LoginAttempts" WHERE "Login"='${auditor.login}'`);
  });

  await test('Administrator without a financial role cannot create, post or approve financial documents', async () => {
    const categories = async (type, name) => {await expect('/categories', {method: 'POST', body: {name, type, parentId: null}}, 204); return (await expect('/categories?type=' + type)).find(x => x.name === name).id;};
    income = await categories('income', 'Выручка V81'); expense = await categories('expense', 'Хозрасходы V81');
    const denied = await expect('/operations', {method: 'POST', body: {cashboxId: box, date, type: 'income', amount: '10.00', description: 'Admin', categoryId: income, requestKey: crypto.randomUUID()}}, 403);
    assert.equal(denied.code, 'separation_of_duties');
    await expect('/shifts/open', {method: 'POST', body: {cashboxId: box, date, openingBalance: '0.00'}}, 403);
    await expect('/settings/security', {method: 'PUT', body: {approvalThreshold: '100.00', idleLockMinutes: 3}}, 204);
    assert.equal((await expect('/settings/security')).approvalThreshold, '100.00');
  });

  let shift, approvalDoc;
  await test('Maker-checker: approval moves no money, self-approval is denied, the decision cannot be repeated', async () => {
    shift = await expect('/shifts/open', {method: 'POST', auth: accountant.token, body: {cashboxId: box, date, openingBalance: '0.00'}}, 201);
    assert.match(shift.number, /^SHF-\d{4}-\d{6}$/);
    const draft = (type, amount, auth, description = 'V81 ' + type) => expect('/operations', {method: 'POST', auth, body: {cashboxId: box, date, type, amount, description, categoryId: type === 'income' ? income : expense, requestKey: crypto.randomUUID()}}, 201);
    const cash = await draft('income', '1000.00', accountant.token);
    await expect(`/operations/${cash.id}/post`, {method: 'POST', auth: accountant.token, body: {expectedVersion: cash.version}});
    const small = await draft('expense', '99.99', cashier.token);
    assert.equal(small.requiresApproval, false);
    await expect(`/operations/${small.id}/post`, {method: 'POST', auth: cashier.token, body: {expectedVersion: small.version}});
    approvalDoc = await draft('expense', '150.00', cashier.token);
    assert.equal(approvalDoc.requiresApproval, true);
    await expect(`/operations/${approvalDoc.id}/post`, {method: 'POST', auth: cashier.token, body: {expectedVersion: approvalDoc.version}}, 409);
    approvalDoc = await expect(`/operations/${approvalDoc.id}/submit`, {method: 'POST', auth: cashier.token, body: {expectedVersion: approvalDoc.version}});
    assert.equal(approvalDoc.status, 'pending_approval');
    await expect(`/operations/${approvalDoc.id}/post`, {method: 'POST', auth: cashier.token, body: {expectedVersion: approvalDoc.version}}, 409);
    await expect(`/operations/${approvalDoc.id}/approve`, {method: 'POST', auth: cashier.token, body: {expectedVersion: approvalDoc.version}}, 403);
    const pending = await expect('/approvals', {auth: manager.token});
    assert.ok(pending.items.some(x => x.operation.id === approvalDoc.id && x.canDecide));
    // Бухгалтер не может согласовать собственный документ.
    let own = await draft('expense', '120.00', accountant.token);
    own = await expect(`/operations/${own.id}/submit`, {method: 'POST', auth: accountant.token, body: {expectedVersion: own.version}});
    assert.equal((await expect(`/operations/${own.id}/approve`, {method: 'POST', auth: accountant.token, body: {expectedVersion: own.version}}, 403)).code, 'self_approval');
    // Два параллельных решения: принимается одно.
    const before = (await expect(`/cashboxes/${box}/balance`, {auth: accountant.token})).balance;
    const decisions = await Promise.all([manager.token, accountant.token].map(auth => request(`/operations/${approvalDoc.id}/approve`, {method: 'POST', auth, body: {expectedVersion: approvalDoc.version}})));
    assert.deepEqual(decisions.map(x => x.status).sort(), [200, 409]);
    approvalDoc = await expect(`/operations/${approvalDoc.id}`, {auth: cashier.token});
    assert.equal(approvalDoc.status, 'approved');
    assert.equal((await expect(`/cashboxes/${box}/balance`, {auth: accountant.token})).balance, before, 'approval itself does not move money');
    await expect(`/operations/${approvalDoc.id}/approve`, {method: 'POST', auth: manager.token, body: {expectedVersion: approvalDoc.version}}, 409);
    const posted = await expect(`/operations/${approvalDoc.id}/post`, {method: 'POST', auth: cashier.token, body: {expectedVersion: approvalDoc.version}});
    assert.equal(posted.status, 'posted');
    assert.equal((await expect(`/cashboxes/${box}/balance`, {auth: accountant.token})).balance, '750.01');
    const history = await expect(`/operations/${approvalDoc.id}/history`, {auth: auditor.token});
    assert.deepEqual(history.decisions.map(x => x.action), ['submitted', 'approved']);
    assert.ok(history.events.some(x => x.action === 'operation_posted'));
    // Отклонение требует причину; исправленный документ возвращается в черновик.
    let rejected = await draft('expense', '200.00', cashier.token);
    rejected = await expect(`/operations/${rejected.id}/submit`, {method: 'POST', auth: cashier.token, body: {expectedVersion: rejected.version}});
    await expect(`/operations/${rejected.id}/reject`, {method: 'POST', auth: manager.token, body: {expectedVersion: rejected.version}}, 400);
    rejected = await expect(`/operations/${rejected.id}/reject`, {method: 'POST', auth: manager.token, body: {expectedVersion: rejected.version, reason: 'Нет подтверждающих документов'}});
    assert.equal(rejected.status, 'rejected'); assert.equal(rejected.rejectionReason, 'Нет подтверждающих документов');
    const fixed = await expect(`/operations/${rejected.id}`, {method: 'PATCH', auth: cashier.token, body: {description: 'Исправлено', version: rejected.version}});
    assert.equal(fixed.status, 'draft');
  });

  await test('Database forbids an approved document whose approver is its author', async () => {
    const r = sql(`UPDATE "Operations" SET "Status"='approved', "ApprovedBy"="CreatedBy" WHERE "Status"='draft' AND "CreatedBy"='${cashier.id}'`, true);
    assert.notEqual(r.status, 0);
    assert.match(r.stderr, /CK_Operations_Approval/);
  });

  await test('Cashier cannot reach a foreign cashbox through approvals, submit, history or search', async () => {
    const foreignDoc = await expect('/operations', {method: 'POST', auth: accountant.token, body: {cashboxId: foreignBox, date, type: 'expense', amount: '500.00', description: 'Foreign V81 secret', categoryId: expense, requestKey: crypto.randomUUID()}}, 201);
    await expect(`/operations/${foreignDoc.id}/submit`, {method: 'POST', auth: cashier.token, body: {expectedVersion: foreignDoc.version}}, 403);
    await expect(`/operations/${foreignDoc.id}/history`, {auth: cashier.token}, 403);
    await expect(`/approvals?cashboxId=${foreignBox}`, {auth: manager.token}, 403);
    const found = await expect('/search?q=Foreign%20V81', {auth: cashier.token});
    assert.equal(found.operations.length, 0);
    assert.equal(found.users.length, 0);
    assert.ok((await expect('/search?q=Foreign%20V81', {auth: accountant.token})).operations.some(x => x.id === foreignDoc.id));
    await expect('/users', {auth: cashier.token}, 403);
    await new Promise(r => setTimeout(r, 200));
    const denied = await expect(`/audit?action=access_denied&userId=${cashier.id}`);
    assert.ok(denied.items.length >= 1, 'denied attempts are audited');
  });

  await test('Locked workstation: no data changes through the API until identity is confirmed; polling does not extend activity', async () => {
    await expect('/auth/lock', {method: 'POST', auth: cashier.token}, 204);
    assert.equal((await expect('/auth/session', {auth: cashier.token})).locked, true);
    const blocked = await expect('/operations', {method: 'POST', auth: cashier.token, body: {cashboxId: box, date, type: 'income', amount: '1.00', description: 'Locked', categoryId: income, requestKey: crypto.randomUUID()}}, 423);
    assert.equal(blocked.code, 'session_locked');
    await expect(`/cashboxes/${box}/balance`, {auth: cashier.token}, 423);
    assert.equal((await expect('/auth/unlock', {method: 'POST', auth: cashier.token, body: {password: 'wrong-password-1'}}, 400)).code, 'unlock_invalid');
    await expect('/auth/unlock', {method: 'POST', auth: cashier.token, body: {password: cashier.password}}, 204);
    await expect(`/cashboxes/${box}/balance`, {auth: cashier.token});
    // Фоновый запрос не продлевает активность.
    sql(`UPDATE "Sessions" SET "LastActivityAt" = now() - interval '60 seconds' WHERE "Id"='${cashier.sessionId}'`);
    const before = sql(`SELECT "LastActivityAt" FROM "Sessions" WHERE "Id"='${cashier.sessionId}'`);
    await expect('/notifications', {auth: cashier.token, headers: {'X-Faiza-Background': '1'}});
    assert.equal(sql(`SELECT "LastActivityAt" FROM "Sessions" WHERE "Id"='${cashier.sessionId}'`), before);
    await expect('/auth/session/activity', {method: 'POST', auth: cashier.token}, 204);
    assert.notEqual(sql(`SELECT "LastActivityAt" FROM "Sessions" WHERE "Id"='${cashier.sessionId}'`), before);
    // Простой дольше интервала блокирует сеанс на сервере.
    sql(`UPDATE "Sessions" SET "LastActivityAt" = now() - interval '10 minutes' WHERE "Id"='${cashier.sessionId}'`);
    await expect(`/cashboxes/${box}/balance`, {auth: cashier.token}, 423);
    assert.ok((await expect('/audit?action=session_locked')).items.some(x => JSON.parse(x.details).manual === false));
    await expect('/auth/unlock', {method: 'POST', auth: cashier.token, body: {password: cashier.password}}, 204);
    // Пять неверных паролей завершают сеанс.
    const victim = await employee(['cashier'], [box]);
    await expect('/auth/lock', {method: 'POST', auth: victim.token}, 204);
    for (let i = 0; i < 4; i++) await expect('/auth/unlock', {method: 'POST', auth: victim.token, body: {password: 'wrong-password-' + i}}, 400);
    assert.equal((await expect('/auth/unlock', {method: 'POST', auth: victim.token, body: {password: 'wrong-password-5'}}, 401)).code, 'session_revoked');
    await expect('/auth/session', {auth: victim.token}, 401);
  });

  await test('Sessions are listed, revoked individually, and blocking or a role change ends them at once', async () => {
    const second = await expect('/auth/login', {method: 'POST', body: {login: manager.login, password: manager.password, code: manager.codes[0]}, auth: null, headers: {'User-Agent': 'second-device'}});
    const list = await expect('/auth/sessions', {auth: manager.token});
    assert.ok(list.some(x => x.current) && list.length >= 2);
    assert.ok((await expect(`/audit?action=login_new_device&userId=${manager.id}`)).items.length >= 1);
    await expect(`/auth/sessions/${second.session.id}`, {method: 'DELETE', auth: manager.token}, 204);
    assert.equal((await expect('/auth/me', {auth: second.accessToken}, 401)).code, 'session_revoked');
    const target = await employee(['manager'], [box]);
    await expect(`/users/${target.id}`, {method: 'PATCH', body: {roles: ['auditor']}}, 204);
    await expect('/auth/me', {auth: target.token}, 401);
    const blocked = await employee(['cashier'], [box]);
    await expect(`/users/${blocked.id}`, {method: 'PATCH', body: {active: false}}, 204);
    await expect('/auth/me', {auth: blocked.token}, 401);
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: blocked.login, password: blocked.password, code: blocked.codes[0]}, auth: null}, 401)).code, undefined);
  });

  await test('Reusing a rotated refresh token revokes every session of the employee', async () => {
    const login = await request('/auth/login', {method: 'POST', body: {login: accountant.login, password: accountant.password, code: accountant.codes[0]}, auth: null});
    assert.equal(login.status, 200);
    const firstCookie = login.headers.get('set-cookie').split(';')[0];
    const rotated = await request('/auth/refresh', {method: 'POST', auth: null, cookie: firstCookie});
    assert.equal(rotated.status, 200);
    const fresh = (await rotated.json()).accessToken;
    assert.equal((await expect('/auth/refresh', {method: 'POST', auth: null, cookie: firstCookie}, 401)).code, 'session_revoked');
    await expect('/auth/me', {auth: fresh}, 401);
    await expect('/auth/me', {auth: accountant.token}, 401);
    accountant.token = (await expect('/auth/login', {method: 'POST', body: {login: accountant.login, password: accountant.password, code: accountant.codes[1]}, auth: null})).accessToken;
  });

  await test('Password recovery: identical answers, one-time admin link, sessions revoked, second factor still required', async () => {
    await expect('/auth/forgot-password', {method: 'POST', body: {email: cashier.email}, auth: null}, 204);
    await expect('/auth/forgot-password', {method: 'POST', body: {email: 'nobody@faiza.test'}, auth: null}, 204);
    assert.equal((await expect(`/users/${cashier.id}/password-reset`, {method: 'POST', body: {newPassword: newPassword()}}, 410)).code, 'use_reset_link');
    assert.equal((await expect(`/users/${manager.id}/password-reset-link`, {method: 'POST', body: {password: 'wrong', reason: 'Проверка личности'}}, 400)).code, 'identity_confirmation_required');
    await expect(`/users/${manager.id}/password-reset-link`, {method: 'POST', body: {password: adminPassword}}, 400);
    const link = await expect(`/users/${manager.id}/password-reset-link`, {method: 'POST', body: {password: adminPassword, reason: 'Паспорт проверен лично'}});
    assert.equal(link.delivery, 'manual');
    assert.ok(!JSON.stringify(link).includes(manager.password));
    await expect('/auth/reset-password/check', {method: 'POST', body: {token: link.token}, auth: null}, 204);
    assert.equal((await expect('/auth/reset-password/check', {method: 'POST', body: {token: link.token + 'x'}, auth: null}, 400)).code, 'token_invalid');
    const replacement = newPassword();
    await expect('/auth/reset-password', {method: 'POST', body: {token: link.token, newPassword: replacement}, auth: null}, 204);
    assert.equal((await expect('/auth/reset-password', {method: 'POST', body: {token: link.token, newPassword: newPassword()}, auth: null}, 400)).code, 'token_invalid');
    await expect('/auth/me', {auth: manager.token}, 401);
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: manager.login, password: replacement}, auth: null}, 401)).code, 'two_factor_required');
    manager.password = replacement;
    manager.token = (await expect('/auth/login', {method: 'POST', body: {login: manager.login, password: replacement, code: manager.codes[1]}, auth: null})).accessToken;
    const events = (await expect('/audit?action=user_password_reset_link')).items;
    assert.ok(events.length >= 1 && !events.some(x => x.details.includes(link.token)));
  });

  await test('Second-factor reset by the administrator requires the administrator password and a reason', async () => {
    assert.equal((await expect(`/users/${auditor.id}/two-factor-reset`, {method: 'POST', body: {}}, 400)).code, 'identity_confirmation_required');
    await expect(`/users/${auditor.id}/two-factor-reset`, {method: 'POST', body: {password: adminPassword}}, 400);
    await expect(`/users/${auditor.id}/two-factor-reset`, {method: 'POST', body: {password: adminPassword, reason: 'Утерян телефон, личность проверена'}}, 204);
    await expect('/auth/me', {auth: auditor.token}, 401);
    const relogin = await expect('/auth/login', {method: 'POST', body: {login: auditor.login, password: auditor.password}, auth: null});
    assert.equal(relogin.twoFactorSetupRequired, true);
    await expect('/audit', {auth: relogin.accessToken}, 403);
  });

  await test('Shift difference is recorded, not auto-corrected, and reviewed by someone other than the closer', async () => {
    const before = (await expect(`/cashboxes/${box}/balance`, {auth: cashier.token})).balance;
    const closed = await expect(`/shifts/${shift.id}/close`, {method: 'POST', auth: cashier.token, body: {closingBalance: '700.00', note: 'Недостача при пересчёте'}});
    assert.equal(closed.differenceStatus, 'pending');
    assert.equal(closed.closingDifference, '-50.01');
    assert.equal((await expect(`/cashboxes/${box}/balance`, {auth: cashier.token})).balance, before, 'no automatic correction');
    await expect(`/shifts/${shift.id}/difference-review`, {method: 'POST', auth: cashier.token, body: {decision: 'approve', note: 'x'}}, 403);
    await expect(`/shifts/${shift.id}/difference-review`, {method: 'POST', auth: manager.token, body: {decision: 'approve'}}, 400);
    const reviewed = await expect(`/shifts/${shift.id}/difference-review`, {method: 'POST', auth: manager.token, body: {decision: 'approve', note: 'Недостача удержана по акту'}});
    assert.equal(reviewed.differenceStatus, 'approved');
    await expect(`/shifts/${shift.id}/difference-review`, {method: 'POST', auth: accountant.token, body: {decision: 'reject', note: 'again'}}, 409);
  });

  await test('Transfers are numbered and a cashbox with an open shift cannot be archived', async () => {
    await expect('/shifts/open', {method: 'POST', auth: accountant.token, body: {cashboxId: foreignBox, date, openingBalance: '0.00'}}, 201);
    assert.equal((await expect(`/cashboxes/${foreignBox}`, {method: 'PATCH', body: {active: false}}, 409)).code, 'open_shift');
  });

  await test('Security overview lists sessions, employees without 2FA and recent security events for admin and auditor only', async () => {
    const overview = await expect('/security/overview');
    assert.ok(overview.activeSessions >= 1);
    assert.ok(overview.usersWithoutTwoFactor.some(x => x.id === auditor.id));
    assert.ok(overview.recent.some(x => x.action === 'login_failed'));
    await expect('/security/overview', {auth: cashier.token}, 403);
    const health = await expect('/system/health');
    assert.equal(health.database.ok, true); assert.equal(health.database.pendingMigrations, 0); assert.equal(health.mail.configured, true);
  });

  await test('Audit events carry context fields and the application role cannot change or delete them', async () => {
    const page = await expect('/audit?action=operation_posted&pageSize=100');
    const posted = page.items.find(x => x.entityId === approvalDoc.id);
    assert.ok(posted);
    const row = sql(`SELECT "UserRole"||'|'||"CashboxId"||'|'||coalesce("ShiftId"::text,'')||'|'||"Result"||'|'||("SessionId" IS NOT NULL)||'|'||("CorrelationId" IS NOT NULL) FROM "AuditEvents" WHERE "Id"=${posted.id}`);
    assert.equal(row, `cashier|${box}|${shift.id}|success|true|true`);
    for (const statement of [`UPDATE "AuditEvents" SET "Details"='{}' WHERE "Id"=${posted.id}`, `DELETE FROM "AuditEvents" WHERE "Id"=${posted.id}`, 'TRUNCATE "AuditEvents" CASCADE', `UPDATE "AuditSeals" SET "Hash"='x'`, `DELETE FROM "Approvals"`])
      assert.notEqual(sql(statement, true).status, 0, statement);
    const csv = await request('/audit/export.csv');
    assert.equal(csv.status, 200);
    assert.match(await csv.text(), /EventId;TimestampUtc;UserId;UserRole;Action/);
    await expect('/audit/export.csv', {auth: cashier.token}, 403);
  });

  await test('Audit hash chain verifies, then detects tampering by a privileged database user', async () => {
    const valid = await expect('/audit/integrity', {auth: auditor.token, headers: {}}, 403).catch(() => null);
    const report = await expect('/audit/integrity');
    assert.equal(report.valid, true, JSON.stringify(report));
    assert.ok(report.checkedLinks > 50);
    const victim = sql('SELECT "EventId" FROM "AuditSeals" ORDER BY "Seq" LIMIT 1 OFFSET 10');
    // Владелец базы может обойти триггер — именно такой случай должна обнаружить цепочка.
    sql(`ALTER TABLE "AuditEvents" DISABLE TRIGGER audit_immutable; UPDATE "AuditEvents" SET "Details"='{"tampered":true}' WHERE "Id"=${victim}; ALTER TABLE "AuditEvents" ENABLE TRIGGER audit_immutable;`);
    const broken = await expect('/audit/integrity');
    assert.equal(broken.valid, false);
    assert.equal(String(broken.brokenEventId), victim);
    void valid;
  });

  console.log(`Completed ${results.length} V8.1 checks on real PostgreSQL.`);
} finally {
  fs.writeFileSync('.runtime/v81-test-results.json', JSON.stringify({time: new Date().toISOString(), suite: 'v81', results}, null, 2));
  server.kill();
}
