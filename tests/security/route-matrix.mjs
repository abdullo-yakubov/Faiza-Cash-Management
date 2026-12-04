// Access matrix over every route published in OpenAPI (Development/Test only).
// node tests/security/route-matrix.mjs <api base> <admin login> <admin password>
// Run only against a disposable local or test database: it creates users for each role.
//
// 1. Anonymous: every /api route except the public allowlist must answer 401.
// 2. Read-only roles (auditor, cashier without cashboxes): every write route must not succeed (2xx = FAIL).
//    400 means the request was rejected by validation before an access decision could be observed; such routes
//    are listed as "inconclusive" so a reviewer can check them by hand.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';

const [base = 'http://localhost:5093', login = 'admin', password] = process.argv.slice(2);
assert.ok(password, 'usage: route-matrix.mjs <base> <admin login> <admin password>');
const headers = {'Content-Type': 'application/json', 'X-Faiza-Request': '1'};

// Routes that are public by design: sign-in, refresh, recovery, health, time, Apple sign-in.
const PUBLIC = [
  /^\/api\/auth\/(login|refresh)$/,
  /^\/api\/auth\/apple\//,
  /^\/api\/apple\/callback$/,
  /^\/api\/recovery\//,
  /^\/api\/auth\/recovery/,
  /^\/api\/auth\/(forgot-password|reset-password(\/check)?)$/,
  /^\/api\/time$/,
  /^\/health/,
  /^\/openapi/,
];
const isPublic = path => PUBLIC.some(rx => rx.test(path));
// Path parameters are filled by their OpenAPI type so that route constraints ({id:guid}, {id:long}) match.
const sample = schema => schema?.format === 'uuid' ? '00000000-0000-0000-0000-000000000001'
  : schema?.type === 'integer' || schema?.type === 'number' ? '1' : schema?.format === 'date' ? '2026-01-01' : 'x';
const fill = (path, params = []) => path.replace(/\{([^}]+)\}/g, (_, name) => sample(params.find(p => p.name === name)?.schema));

async function call(method, path, token, body) {
  const response = await fetch(base + path, {
    method, redirect: 'manual',
    headers: {...headers, ...(token ? {Authorization: 'Bearer ' + token} : {})},
    body: method === 'GET' || method === 'DELETE' ? undefined : JSON.stringify(body ?? {}),
  });
  await response.arrayBuffer();
  return response.status;
}

async function signIn(user, secret) {
  const response = await fetch(base + '/api/auth/login', {method: 'POST', headers, body: JSON.stringify({login: user, password: secret})});
  assert.equal(response.status, 200, 'login ' + user);
  return (await response.json()).accessToken;
}

const spec = await (await fetch(base + '/openapi/v1.json')).json();
const routes = Object.entries(spec.paths).flatMap(([path, ops]) => Object.entries(ops).filter(([m]) => m !== 'parameters').map(([m, op]) =>
  ({method: m.toUpperCase(), path, url: fill(path, [...(ops.parameters ?? []), ...(op.parameters ?? [])])})));
const failures = [], inconclusive = [];

// 1. Anonymous sweep.
let anonymousChecked = 0;
for (const r of routes) {
  if (isPublic(r.path) || !r.path.startsWith('/api/')) continue;
  const status = await call(r.method, r.url);
  anonymousChecked++;
  if (status !== 401) failures.push(`anonymous ${r.method} ${r.path} -> ${status} (expected 401)`);
}

// 2. Read-only roles.
const admin = await signIn(login, password);
const suffix = crypto.randomBytes(3).toString('hex');
const roleTokens = {};
for (const role of ['auditor', 'cashier']) {
  const secret = crypto.randomBytes(12).toString('hex') + 'Aa1';
  const response = await fetch(base + '/api/users', {method: 'POST', headers: {...headers, Authorization: 'Bearer ' + admin},
    body: JSON.stringify({login: `rm_${role}_${suffix}`, fullName: `Route matrix ${role}`, password: secret, roles: [role], mustChangePassword: false})});
  assert.ok(response.status === 200 || response.status === 201, 'create ' + role + ': ' + response.status);
  roleTokens[role] = await signIn(`rm_${role}_${suffix}`, secret);
}

// Writes a read-only user may legitimately make about their own account.
const SELF_SERVICE = [/^\/api\/auth\//, /^\/api\/2fa\//, /^\/api\/me\//, /^\/api\/profile/, /^\/api\/notifications\/.*read/, /^\/api\/assistant\/ask$/];
let writesChecked = 0;
for (const [role, token] of Object.entries(roleTokens)) {
  for (const r of routes) {
    if (r.method === 'GET' || isPublic(r.path) || SELF_SERVICE.some(rx => rx.test(r.path))) continue;
    const status = await call(r.method, r.url, token);
    writesChecked++;
    if (status >= 200 && status < 300) failures.push(`${role} ${r.method} ${r.path} -> ${status} (write succeeded)`);
    else if (status === 400 || status === 422) inconclusive.push(`${role} ${r.method} ${r.path} -> ${status}`);
  }
}

console.log(JSON.stringify({routes: routes.length, anonymousChecked, writesChecked, failures, inconclusiveCount: inconclusive.length, inconclusive}, null, 2));
if (failures.length) process.exitCode = 1;
