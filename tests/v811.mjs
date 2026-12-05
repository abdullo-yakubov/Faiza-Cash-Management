// V8.1.1 — стабилизация backend: почта через Mailpit, блокировка сеанса, защита от блокировки чужих
// учётных записей, хранение секретов 2FA, конкурентный аудит, полная матрица RBAC, межфилиальная изоляция.
// Требует Mailpit: SMTP 127.0.0.1:1026, API http://127.0.0.1:8026 (переопределяется FAIZA_MAILPIT_SMTP / FAIZA_MAILPIT_API).
// Пересоздаёт схему public базы <имя>_test.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {startApi, totp, newPassword, today} from './support/v81-harness.mjs';

const mailApi = process.env.FAIZA_MAILPIT_API || 'http://127.0.0.1:8026';
const [smtpHost, smtpPort] = (process.env.FAIZA_MAILPIT_SMTP || '127.0.0.1:1026').split(':');
const mailpitUp = await fetch(mailApi + '/api/v1/info').then(r => r.ok).catch(() => false);
if (!mailpitUp) { console.error(`SKIP: Mailpit недоступен (${mailApi}). Запустите: docker run -d -p 127.0.0.1:1026:1025 -p 127.0.0.1:8026:8025 axllent/mailpit`); process.exit(2); }
await fetch(mailApi + '/api/v1/messages', {method: 'DELETE'});

const api = await startApi({name: 'v811', extra: {
  Recovery__Origin: 'http://127.0.0.1:5183', Recovery__From: 'noreply@faiza.test', Recovery__SmtpHost: smtpHost, Recovery__SmtpPort: smtpPort, Recovery__SmtpSsl: 'false'
}});
const {sql, request, expect, test, results, state} = api;
const date = today();
/** Ждёт письмо на адрес; возвращает текст письма или null. */
async function mailTo(address, subjectPart, timeout = 15000) {
  for (const started = Date.now(); Date.now() - started < timeout; await new Promise(r => setTimeout(r, 300))) {
    const list = await (await fetch(`${mailApi}/api/v1/search?query=${encodeURIComponent('to:' + address)}`)).json();
    const message = list.messages?.find(m => m.Subject.includes(subjectPart));
    if (message) return (await (await fetch(`${mailApi}/api/v1/message/${message.ID}`)).json()).Text;
  }
  return null;
}
const tokenFrom = text => decodeURIComponent(/reset-password\?token=([^\s]+)/.exec(text)[1]);

try {
  const admin = await api.bootstrapAdmin();
  const currency = (await expect('/currencies'))[0];
  const boxA = (await expect('/cashboxes', {method: 'POST', body: {name: 'Душанбе А', currencyId: currency.id, branchId: 1}}, 201)).id;
  const boxB = (await expect('/cashboxes', {method: 'POST', body: {name: 'Худжанд Б', currencyId: currency.id, branchId: 2}}, 201)).id;
  for (const [name, type] of [['Приход 811', 'income'], ['Расход 811', 'expense']]) await expect('/categories', {method: 'POST', body: {name, type, parentId: null}}, 204);
  const cats = await expect('/categories');
  const income = cats.find(x => x.name === 'Приход 811').id, expense = cats.find(x => x.name === 'Расход 811').id;
  const cashier = await api.employee(['cashier'], [boxA], {email: `cashier.${Date.now()}@faiza.test`});
  const accountant = await api.employee(['accountant'], [boxA]);
  const accountantB = await api.employee(['accountant'], [boxB]);
  const manager = await api.employee(['manager'], [boxA]);
  const auditor = await api.employee(['auditor'], [boxA]);

  await test('Mailpit: recovery email arrives only for an existing address; one-time link; 2FA still required; notice of change', async () => {
    await expect('/auth/forgot-password', {method: 'POST', body: {email: cashier.email}, auth: null}, 204);
    await expect('/auth/forgot-password', {method: 'POST', body: {email: 'stranger@faiza.test'}, auth: null}, 204);
    const text = await mailTo(cashier.email, 'Восстановление');
    assert.ok(text, 'recovery email delivered to Mailpit');
    assert.match(text, /http:\/\/127\.0\.0\.1:5183\/#\/reset-password\?token=/);
    assert.equal(await mailTo('stranger@faiza.test', 'Восстановление', 2000), null, 'no email for an unknown address');
    const token = tokenFrom(text);
    await expect('/auth/reset-password/check', {method: 'POST', body: {token}, auth: null}, 204);
    const fresh = newPassword();
    await expect('/auth/reset-password', {method: 'POST', body: {token, newPassword: fresh}, auth: null}, 204);
    assert.equal((await expect('/auth/reset-password', {method: 'POST', body: {token, newPassword: newPassword()}, auth: null}, 400)).code, 'token_invalid');
    assert.equal((await expect('/auth/me', {auth: cashier.token}, 401)).code, 'session_revoked');
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: cashier.email, password: fresh}, auth: null}, 401)).code, 'two_factor_required');
    assert.ok(await mailTo(cashier.email, 'изменён'), 'password change notice delivered');
    cashier.password = fresh;
    const relogin = await request('/auth/login', {method: 'POST', body: {login: cashier.login, password: fresh, code: cashier.codes[0]}, auth: null});
    cashier.token = (await relogin.json()).accessToken; cashier.cookie = relogin.headers.get('set-cookie').split(';')[0];
    const repeat = await expect('/auth/session', {auth: cashier.token}); cashier.sessionId = repeat.id;
  });

  await test('Older recovery links stop working after a newer one is used, and after the employee is blocked', async () => {
    await fetch(mailApi + '/api/v1/messages', {method: 'DELETE'});
    const person = await api.employee(['auditor'], [boxA], {email: `person.${Date.now()}@faiza.test`});
    await expect('/auth/forgot-password', {method: 'POST', body: {email: person.email}, auth: null}, 204);
    const first = tokenFrom(await mailTo(person.email, 'Восстановление'));
    // Повторный запрос того же адреса в течение двух минут не отправляет второе письмо (защита от рассылки).
    // Ссылку администратора сервер отправляет письмом, если у сотрудника есть почта; иначе возвращает её в ответе.
    const adminLink = async () => {
      await fetch(mailApi + '/api/v1/messages', {method: 'DELETE'});
      const issued = await expect(`/users/${person.id}/password-reset-link`, {method: 'POST', body: {password: admin.password, reason: 'Проверка'}});
      return issued.delivery === 'email' ? tokenFrom(await mailTo(person.email, 'Сброс пароля')) : issued.token;
    };
    const second = await adminLink();
    await expect('/auth/reset-password', {method: 'POST', body: {token: second, newPassword: newPassword()}, auth: null}, 204);
    assert.equal((await expect('/auth/reset-password/check', {method: 'POST', body: {token: first}, auth: null}, 400)).code, 'token_invalid');
    const third = await adminLink();
    await expect(`/users/${person.id}`, {method: 'PATCH', body: {active: false}}, 204);
    assert.equal((await expect('/auth/reset-password', {method: 'POST', body: {token: third, newPassword: newPassword()}, auth: null}, 400)).code, 'token_invalid');
  });

  await test('Locked session: no reading of financial data, no document changes, no token refresh, background header bypasses nothing', async () => {
    await expect('/shifts/open', {method: 'POST', auth: accountant.token, body: {cashboxId: boxA, date, openingBalance: '0.00'}}, 201);
    const doc = await expect('/operations', {method: 'POST', auth: cashier.token, body: {cashboxId: boxA, date, type: 'income', amount: '10.00', description: 'До блокировки', categoryId: income, requestKey: crypto.randomUUID()}}, 201);
    await expect('/auth/lock', {method: 'POST', auth: cashier.token}, 204);
    for (const path of [`/operations?cashboxId=${boxA}`, `/operations/${doc.id}`, `/operations/${doc.id}/document.pdf`, `/cashboxes/${boxA}/balance`, `/reports/cashbook?cashboxId=${boxA}&from=${date}&to=${date}`,
      `/reports/cash.csv?cashboxId=${boxA}&from=${date}&to=${date}`, `/dashboard?cashboxId=${boxA}`, '/notifications', '/search?q=%D0%94%D0%BE', '/approvals', `/shifts?cashboxId=${boxA}`, '/cashboxes'])
      for (const headers of [{}, {'X-Faiza-Background': '1'}])
        assert.equal((await request(path, {auth: cashier.token, headers})).status, 423, path + JSON.stringify(headers));
    await expect(`/operations/${doc.id}`, {method: 'PATCH', auth: cashier.token, body: {description: 'изменено', version: doc.version}}, 423);
    await expect(`/operations/${doc.id}/post`, {method: 'POST', auth: cashier.token, body: {expectedVersion: doc.version}}, 423);
    await expect(`/operations/${doc.id}?version=${doc.version}`, {method: 'DELETE', auth: cashier.token}, 423);
    const refreshed = await request('/auth/refresh', {method: 'POST', auth: null, cookie: cashier.cookie});
    assert.equal(refreshed.status, 423, 'refresh must not issue tokens for a locked session');
    assert.equal((await refreshed.json()).code, 'session_locked');
    assert.equal((await expect('/auth/unlock', {method: 'POST', auth: cashier.token, headers: {'X-Faiza-Background': '1'}, body: {password: 'wrong-password-9'}}, 400)).code, 'unlock_invalid');
    await expect('/auth/unlock', {method: 'POST', auth: cashier.token, body: {password: cashier.password}}, 204);
    assert.equal((await request('/auth/refresh', {method: 'POST', auth: null, cookie: cashier.cookie})).status, 200, 'refresh works again after unlock');
    assert.equal((await expect(`/operations/${doc.id}`, {auth: cashier.token})).description, 'До блокировки');
    // Простой: фоновый запрос не продлевает активность и не обходит серверную блокировку.
    sql(`UPDATE "Sessions" SET "LastActivityAt" = now() - interval '10 minutes' WHERE "UserId"='${cashier.id}' AND "RevokedAt" IS NULL`);
    assert.equal((await request('/notifications', {auth: cashier.token, headers: {'X-Faiza-Background': '1'}})).status, 423);
    assert.equal((await request('/auth/refresh', {method: 'POST', auth: null, cookie: cashier.cookie})).status, 401, 'rotated cookie is not reusable');
  });

  await test('Failed logins from elsewhere cannot lock out an employee at a known workstation; unknown addresses are still limited', async () => {
    const victim = await api.employee(['manager'], [boxA]);
    // Десять неудач с чужого адреса (203.0.113.7) — сценарий намеренной блокировки чужой учётной записи.
    sql(`INSERT INTO "LoginAttempts" ("Login","Ip","Succeeded","CreatedAt") SELECT '${victim.login}','203.0.113.7',false,now() FROM generate_series(1,10)`);
    // Сотрудник уже успешно входил с этого адреса, поэтому вход не блокируется.
    const ok = await request('/auth/login', {method: 'POST', body: {login: victim.login, password: victim.password, code: victim.codes[0]}, auth: null});
    assert.equal(ok.status, 200, 'known address is not locked by foreign failures');
    // Без истории успешных входов с этого адреса действует общий лимит учётной записи.
    sql(`DELETE FROM "LoginAttempts" WHERE "Login"='${victim.login}' AND "Succeeded"`);
    assert.equal((await expect('/auth/login', {method: 'POST', body: {login: victim.login, password: victim.password, code: victim.codes[1]}, auth: null}, 429)).code, 'login_locked');
    sql(`DELETE FROM "LoginAttempts" WHERE "Login"='${victim.login}'`);
  });

  await test('TOTP secrets are encrypted at rest and recovery codes are stored only as SHA-256 hashes', async () => {
    const row = sql(`SELECT "TotpSecret"||'|'||array_to_string("RecoveryCodes",',') FROM "Users" WHERE "Id"='${auditor.id}'`);
    const [secret, codes] = row.split('|');
    assert.ok(!secret.includes(auditor.secret), 'base32 secret is not stored');
    assert.ok(secret.startsWith('CfDJ8'), 'Data Protection payload');
    const hashes = codes.split(',');
    assert.equal(hashes.length, 8);
    assert.ok(hashes.every(x => /^[0-9A-F]{64}$/.test(x)));
    assert.ok(!auditor.codes.some(code => codes.includes(code.replaceAll('-', ''))));
    const expected = crypto.createHash('sha256').update(auditor.codes[3].replaceAll('-', '')).digest('hex').toUpperCase();
    assert.ok(hashes.includes(expected));
  });

  await test('Concurrent audit appends keep a gap-free, verifiable hash chain', async () => {
    await Promise.all(Array.from({length: 40}, (_, i) => expect('/categories', {method: 'POST', body: {name: 'Параллель ' + i, type: i % 2 ? 'income' : 'expense', parentId: null}}, 204)));
    await Promise.all(Array.from({length: 3}, () => expect('/audit/integrity')));
    const report = await expect('/audit/integrity');
    assert.equal(report.valid, true, JSON.stringify(report));
    assert.equal(sql('SELECT count(*) FROM "AuditSeals"'), sql('SELECT count(*) FROM "AuditEvents" WHERE "Id" <= (SELECT max("EventId") FROM "AuditSeals")'));
    assert.equal(sql('SELECT max("Seq") - count(*) FROM "AuditSeals"'), '0');
  });

  // Полная матрица: для каждого действия — роли, которым оно разрешено. Остальные обязаны получить 403.
  await test('RBAC matrix for all five roles in production configuration', async () => {
    // Предыдущий тест повторно использовал cookie кассира, и сервер завершил все его сеансы: нужен новый вход.
    Object.assign(cashier, {token: (await api.employee(['cashier'], [boxA])).token});
    const doc = await expect('/operations', {method: 'POST', auth: cashier.token, body: {cashboxId: boxA, date, type: 'expense', amount: '1.00', description: 'Матрица', categoryId: expense, requestKey: crypto.randomUUID()}}, 201);
    const shift = (await expect(`/shifts?cashboxId=${boxA}`, {auth: accountant.token}))[0];
    const people = {admin: admin.token, accountant: accountant.token, cashier: cashier.token, manager: manager.token, auditor: auditor.token};
    const someone = cashier.id;
    const matrix = [
      ['GET', '/users', null, 'admin'], ['POST', '/users', {}, 'admin'], ['GET', '/access', null, 'admin'], ['GET', '/backups/status', null, 'admin'],
      ['GET', '/system/health', null, 'admin'], ['POST', `/users/${someone}/password-reset-link`, {}, 'admin'], ['POST', `/users/${someone}/two-factor-reset`, {}, 'admin'],
      ['DELETE', `/users/${someone}/sessions/x`, null, ''], ['POST', '/branches', {}, 'admin'], ['POST', '/cashboxes', {}, 'admin'], ['PUT', `/cashboxes/${boxA}/opening`, {}, 'admin'],
      ['PUT', '/settings/security', {}, 'admin'], ['GET', '/settings/security', null, 'admin auditor'], ['GET', '/security/overview', null, 'admin auditor'],
      ['GET', '/audit/export.csv', null, 'admin auditor'], ['GET', '/audit', null, 'admin accountant manager auditor'],
      ['GET', '/settlements', null, 'admin accountant manager auditor'], ['GET', '/reports/settlements', null, 'admin accountant manager auditor'],
      ['POST', '/settlements', {}, 'accountant manager'], ['GET', '/representatives', null, 'admin accountant manager'],
      ['POST', '/representative-receipts', {}, 'accountant manager'], ['POST', '/categories', {}, 'admin accountant'], ['POST', '/document-types', {}, 'admin accountant'],
      ['POST', '/operations', {cashboxId: boxA, date, type: 'income', amount: '1.00', description: 'm', categoryId: income, requestKey: crypto.randomUUID()}, 'accountant cashier'],
      ['POST', `/operations/${doc.id}/reversals`, {reason: ''}, 'accountant'], ['POST', `/operations/${doc.id}/approve`, {expectedVersion: 0}, 'accountant manager'],
      ['POST', `/operations/${doc.id}/reject`, {expectedVersion: 0}, 'accountant manager'], ['POST', `/operations/${doc.id}/submit`, {expectedVersion: 0}, 'accountant cashier'],
      ['POST', '/shifts/open', {cashboxId: boxA, date, openingBalance: '0.00'}, 'accountant cashier'], ['POST', `/shifts/${shift.id}/difference-review`, {}, 'accountant manager'],
      ['GET', '/approvals', null, 'accountant cashier manager auditor'],
      ['GET', `/cashboxes/${boxA}/balance`, null, 'admin accountant cashier manager auditor'], ['GET', `/reports/cashbook?cashboxId=${boxA}&from=${date}&to=${date}`, null, 'admin accountant cashier manager auditor'],
      ['GET', `/operations/${doc.id}/history`, null, 'admin accountant cashier manager auditor'], ['GET', '/search?q=Ма', null, 'admin accountant cashier manager auditor'],
    ];
    const failures = [];
    for (const [method, path, body, allowedRoles] of matrix) {
      if (!allowedRoles && path.includes('/sessions/x')) continue;
      for (const [role, auth] of Object.entries(people)) {
        const status = (await request(path, {method, body: body ?? undefined, auth})).status;
        const allowed = allowedRoles.split(' ').includes(role);
        if (allowed ? [401, 403, 423].includes(status) : status !== 403) failures.push(`${role} ${method} ${path}: ${status} (${allowed ? 'expected access' : 'expected 403'})`);
      }
    }
    assert.deepEqual(failures, []);
  });

  await test('Branch isolation: an accountant of one branch sees nothing of another branch', async () => {
    await expect('/shifts/open', {method: 'POST', auth: accountantB.token, body: {cashboxId: boxB, date, openingBalance: '0.00'}}, 201);
    const secret = await expect('/operations', {method: 'POST', auth: accountantB.token, body: {cashboxId: boxB, date, type: 'income', amount: '77.00', description: 'Худжанд секрет', categoryId: income, requestKey: crypto.randomUUID()}}, 201);
    await expect(`/operations/${secret.id}/post`, {method: 'POST', auth: accountantB.token, body: {expectedVersion: secret.version}});
    const party = (await expect('/counterparties', {method: 'POST', body: {name: 'Контрагент Б', kind: 'client'}}, 204), (await expect('/counterparties?q=Контрагент%20Б'))[0]);
    const debt = await expect('/settlements', {method: 'POST', auth: accountantB.token, body: {counterpartyId: party.id, direction: 'receivable', basisType: 'manual', basisReference: 'Б-1', totalAmount: '50.00', dueDate: date, branchId: 2, requestKey: crypto.randomUUID()}}, [200, 201]);
    const a = accountant.token;
    assert.ok(!(await expect('/cashboxes', {auth: a})).some(x => x.id === boxB));
    assert.ok(!(await expect('/branches', {auth: a})).some(x => x.id === 2));
    for (const path of [`/operations?cashboxId=${boxB}`, `/operations/${secret.id}`, `/cashboxes/${boxB}/balance`, `/dashboard?cashboxId=${boxB}`, `/reports/cashbook?cashboxId=${boxB}&from=${date}&to=${date}`,
      `/approvals?cashboxId=${boxB}`, `/settlements/${debt.id}`, `/operations/${secret.id}/history`, `/shifts?cashboxId=${boxB}`, `/reports/branch.pdf?branchId=2&from=${date}&to=${date}`])
      assert.ok([403, 404].includes((await request(path, {auth: a})).status), path);
    const visibleDebts = await expect('/settlements', {auth: a});
    assert.ok(!(visibleDebts.items ?? visibleDebts).some(x => x.id === debt.id), 'foreign branch debt hidden');
    assert.equal((await expect('/search?q=%D0%A5%D1%83%D0%B4%D0%B6%D0%B0%D0%BD%D0%B4', {auth: a})).operations.length, 0);
    assert.ok(!(await expect('/audit?pageSize=100', {auth: a})).items.some(x => x.entityId === secret.id && x.entity === 'operation'));
    await expect('/transfers', {method: 'POST', auth: a, body: {sourceCashboxId: boxA, targetCashboxId: boxB, date, amount: '1.00', description: 'x', requestKey: crypto.randomUUID()}}, 403);
  });

  const passed = results.filter(x => x.status === 'passed').length;
  console.log(`Completed ${results.length} V8.1.1 checks: ${passed} passed, ${results.length - passed} failed.`);
} finally {
  fs.writeFileSync('.runtime/v811-test-results.json', JSON.stringify({time: new Date().toISOString(), suite: 'v811', results: api.results}, null, 2));
  await api.stop();
}
