// Общая обвязка наборов V8.1: свой экземпляр API на <имя>_test в конфигурации рабочей среды.
import {loadConfig, pgTool} from './environment.mjs';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {spawn, spawnSync} from 'node:child_process';

export function totp(secret, shift = 0) {
  const bits = [...secret].map(x => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(x).toString(2).padStart(5, '0')).join('');
  const key = Buffer.from(bits.match(/.{8}/g).map(x => parseInt(x, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30000) + shift));
  const hash = crypto.createHmac('sha1', key).update(counter).digest(), offset = hash.at(-1) & 15;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1e6).padStart(6, '0');
}
export const newPassword = () => crypto.randomBytes(12).toString('hex') + 'Aa1';
export const today = () => new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date());

/** Запускает API и возвращает помощники. extra — дополнительные переменные окружения. */
export async function startApi({name, extra = {}}) {
  const cfg = loadConfig();
  Object.assign(cfg, {
    ConnectionStrings__CashDb: cfg.ConnectionStrings__CashDb.replace(/Database=([^;]+)/, 'Database=$1_test'),
    ASPNETCORE_URLS: 'http://127.0.0.1:5081', ASPNETCORE_ENVIRONMENT: 'Test', Logs__Directory: '.runtime/test-logs',
    DataProtection__KeysDirectory: `.runtime/test-keys-${name}`, Jwt__Issuer: 'FaizaCash', Jwt__Audience: 'FaizaCash',
    Security__RequireTwoFactor: 'true', Security__SeparateAdminDuties: 'true', Security__AllowAdminPasswordSet: 'false',
    RateLimits__login: '1000', RateLimits__password: '1000',
    Seed__AdminLogin: 'admin', Seed__AdminPassword: newPassword(), ...extra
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
  fs.rmSync(`.runtime/test-keys-${name}`, {recursive: true, force: true});
  sql('DROP SCHEMA public CASCADE; CREATE SCHEMA public;');
  const base = 'http://127.0.0.1:5081';
  const log = fs.openSync(`.runtime/${name}-server.log`, 'w');
  const server = spawn('dotnet', [process.env.FAIZA_API_DLL || 'backend/src/FaizaDistribution.Api/bin/Debug/net10.0/FaizaDistribution.Api.dll'], {env: {...process.env, ...cfg}, stdio: ['ignore', log, log]});
  for (let i = 0; i < 160; i++) {try {if ((await fetch(base + '/health')).ok) break;} catch {} await new Promise(r => setTimeout(r, 250)); if (i === 159) throw new Error(`API startup failed; inspect .runtime/${name}-server.log`);}

  const state = {token: null};
  const request = (path, {method = 'GET', body, auth = state.token, headers = {}, cookie} = {}) => fetch(base + (path.startsWith('/health') ? '' : '/api') + path, {method,
    headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1', 'User-Agent': 'faiza-tests', ...(auth ? {Authorization: 'Bearer ' + auth} : {}), ...(cookie ? {Cookie: cookie} : {}), ...headers},
    body: body === undefined ? undefined : JSON.stringify(body)});
  async function expect(path, options = {}, status = 200) {
    const response = await request(path, options), text = await response.text();
    const allowed = Array.isArray(status) ? status : [status];
    assert.ok(allowed.includes(response.status), `${options.method || 'GET'} ${path}: ${response.status} ${text.slice(0, 300)}`);
    try { return text ? JSON.parse(text) : null; } catch { return text; }
  }
  const results = [];
  async function test(title, run) {
    try {await run(); results.push({name: title, status: 'passed'}); console.log('PASS ' + title);}
    catch (error) {results.push({name: title, status: 'failed', error: error.message}); console.error('FAIL ' + title + ': ' + error.message); process.exitCode = 1;}
  }
  /** Первый вход администратора: смена пароля и обязательная 2FA. */
  async function bootstrapAdmin() {
    state.token = (await expect('/auth/login', {method: 'POST', body: {login: 'admin', password: cfg.Seed__AdminPassword}, auth: null})).accessToken;
    const password = newPassword();
    state.token = (await expect('/auth/change-password', {method: 'POST', body: {oldPassword: cfg.Seed__AdminPassword, newPassword: password}})).accessToken;
    const setup = await expect('/auth/2fa/setup', {method: 'POST', body: {password}});
    const enabled = await expect('/auth/2fa/enable', {method: 'POST', body: {code: totp(setup.secret)}});
    state.token = enabled.session.accessToken;
    return {password, secret: setup.secret, codes: enabled.recoveryCodes, token: state.token};
  }
  /** Сотрудник с подключённой 2FA; cookie — refresh-токен текущего сеанса. */
  async function employee(roles, boxes = [], extraBody = {}) {
    const password = newPassword(), login = roles[0] + crypto.randomBytes(4).toString('hex');
    const user = await expect('/users', {method: 'POST', body: {login, password, fullName: 'Сотрудник ' + login, roles, mustChangePassword: false, ...extraBody}}, 201);
    for (const cashboxId of boxes) await expect('/access', {method: 'POST', body: {userId: user.id, cashboxId}}, 204);
    const first = await expect('/auth/login', {method: 'POST', body: {login, password}, auth: null});
    const setup = await expect('/auth/2fa/setup', {method: 'POST', auth: first.accessToken, body: {password}});
    const response = await request('/auth/2fa/enable', {method: 'POST', auth: first.accessToken, body: {code: totp(setup.secret)}});
    assert.equal(response.status, 200);
    const cookie = response.headers.get('set-cookie').split(';')[0];
    const enabled = await response.json();
    return {...user, login, password, secret: setup.secret, codes: enabled.recoveryCodes, token: enabled.session.accessToken, sessionId: enabled.session.session.id, cookie};
  }
  const stop = () => new Promise(resolve => { if (server.exitCode !== null) return resolve(); server.once('exit', resolve); server.kill(); });
  return {cfg, sql, request, expect, test, results, state, bootstrapAdmin, employee, stop};
}
