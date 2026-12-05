// API latency benchmark on synthetic databases. Starts its own API process per database and stops only that process.
// node tests/perf/api-benchmark.mjs --label=before --dbs=faiza_a3_perf_10k,faiza_a3_perf_50k,faiza_a3_perf_100k
//   [--port=5093] [--requests=200] [--parallel=8] [--build=Release] [--cache=0 turns the analytics cache off]
// Credentials and the base connection string come from .runtime/local.json (local only); the database name is replaced.
// Results: .runtime/perf/<label>.json. Run only on a disposable local stand.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import {spawn, execFileSync} from 'node:child_process';

const args = Object.fromEntries(process.argv.slice(2).map(a => a.replace(/^--/, '').split('=')));
const label = args.label ?? 'run';
const port = Number(args.port ?? 5093);
const total = Number(args.requests ?? 200);
const parallel = Number(args.parallel ?? 8);
const build = args.build ?? 'Release';
const dbs = (args.dbs ?? 'faiza_a3_perf_10k,faiza_a3_perf_50k,faiza_a3_perf_100k').split(',');
const local = JSON.parse(fs.readFileSync('.runtime/local.json', 'utf8'));
const adminPassword = args.password ?? process.env.FAIZA_BENCH_PASSWORD;
assert.ok(adminPassword, 'set FAIZA_BENCH_PASSWORD or --password');
const dll = path.resolve(args.dll ?? `backend/src/FaizaDistribution.Api/bin/${build}/net10.0/FaizaDistribution.Api.dll`);
assert.ok(fs.existsSync(dll), 'build first: dotnet build backend/FaizaDistribution.sln -c ' + build);
const base = `http://127.0.0.1:${port}`;
const headers = {'Content-Type': 'application/json', 'X-Faiza-Request': '1'};

function memoryMb(pid) {
  try {
    const out = execFileSync('tasklist', ['/FI', `PID eq ${pid}`, '/FO', 'CSV', '/NH'], {encoding: 'utf8'});
    const kb = Number(out.split('","')[4]?.replace(/[^\d]/g, ''));
    return Number.isFinite(kb) ? Math.round(kb / 1024) : null;
  } catch { return null; }
}

async function waitHealthy(child) {
  for (let i = 0; i < 120; i++) {
    if (child.exitCode !== null) throw new Error('API exited with ' + child.exitCode);
    try { if ((await fetch(base + '/health')).ok) return; } catch { /* starting */ }
    await new Promise(r => setTimeout(r, 500));
  }
  throw new Error('API did not become healthy');
}

async function measure(name, method, url, token, body) {
  const call = async () => {
    const started = performance.now();
    const r = await fetch(base + url, {method, headers: {...headers, Authorization: 'Bearer ' + token}, body: body ? JSON.stringify(body) : undefined});
    const bytes = (await r.arrayBuffer()).byteLength;
    return {ms: performance.now() - started, ok: r.ok, status: r.status, bytes};
  };
  const first = await call(); // cold call: plan cache, JIT
  const times = []; let failed = 0, bytes = 0, next = 0;
  const wall = performance.now();
  await Promise.all(Array.from({length: parallel}, async () => {
    while (next++ < total) {
      const r = await call();
      times.push(r.ms); bytes = r.bytes; if (!r.ok) failed++;
    }
  }));
  const seconds = (performance.now() - wall) / 1000;
  times.sort((a, b) => a - b);
  const at = q => +times[Math.min(times.length - 1, Math.ceil(times.length * q) - 1)].toFixed(1);
  return {name, coldMs: +first.ms.toFixed(1), coldStatus: first.status, p50: at(0.5), p95: at(0.95), p99: at(0.99),
    throughput: +(times.length / seconds).toFixed(1), errorRate: +(failed / times.length).toFixed(4), responseBytes: bytes};
}

const results = {label, at: new Date().toISOString(), machine: `${os.cpus()[0].model}, ${os.cpus().length} threads, ${Math.round(os.totalmem() / 2 ** 30)} GB`,
  node: process.version, build, requests: total, parallel, databases: []};
for (const db of dbs) {
  assert.match(db, /^faiza_[a-z0-9_]+_perf_[a-z0-9]+$/);
  const env = {...process.env, ...local, ASPNETCORE_URLS: base, ASPNETCORE_ENVIRONMENT: 'Development',
    ConnectionStrings__CashDb: local.ConnectionStrings__CashDb.replace(/Database=[^;]+/, 'Database=' + db),
    Logging__LogLevel__Default: 'Warning', 'Logging__LogLevel__Microsoft.EntityFrameworkCore': 'Warning', Backups__IntervalHours: '0',
    ...(args.cache !== undefined ? {Analytics__CacheSeconds: args.cache} : {})};
  const child = spawn('dotnet', [dll], {env, stdio: 'ignore'});
  try {
    await waitHealthy(child);
    const login = await (await fetch(base + '/api/auth/login', {method: 'POST', headers, body: JSON.stringify({login: local.Seed__AdminLogin, password: adminPassword})})).json();
    assert.ok(login.accessToken, 'login failed');
    const token = login.accessToken;
    const boxes = await (await fetch(base + '/api/cashboxes', {headers: {...headers, Authorization: 'Bearer ' + token}})).json();
    const box = boxes.find(b => b.code?.startsWith('SYN-'))?.id ?? boxes[0]?.id;
    const to = new Date().toISOString().slice(0, 10), from = new Date(Date.now() - 29 * 864e5).toISOString().slice(0, 10);
    const memBefore = memoryMb(child.pid);
    const endpoints = [
      ['dashboard', 'GET', `/api/dashboard?from=${from}&to=${to}`],
      ['operations page', 'GET', `/api/operations?cashboxId=${box}&from=${from}&to=${to}&pageSize=25`],
      ['cashbook report', 'GET', `/api/reports/cashbook?cashboxId=${box}&from=${from}&to=${to}`],
      ['analytics finance', 'GET', `/api/analytics/finance?from=${from}&to=${to}`],
      ['analytics distribution', 'GET', `/api/analytics/distribution?from=${from}&to=${to}`],
      ['assistant ask', 'POST', `/api/assistant/ask?from=${from}&to=${to}`, {question: 'Какие операции требуют внимания?'}],
    ];
    const rows = [];
    let peak = memBefore ?? 0;
    const sampler = setInterval(() => { const m = memoryMb(child.pid); if (m && m > peak) peak = m; }, 500);
    for (const [name, method, url, body] of endpoints) {
      // Heavy analytics get fewer requests so a run stays within minutes.
      rows.push(await measure(name, method, url, token, body));
      console.log(db, JSON.stringify(rows.at(-1)));
    }
    clearInterval(sampler);
    results.databases.push({database: db, memoryMbStart: memBefore, memoryMbPeak: peak, endpoints: rows});
  } finally {
    child.kill();
    await new Promise(r => child.exitCode !== null ? r() : child.once('exit', r));
  }
}
fs.mkdirSync('.runtime/perf', {recursive: true});
fs.writeFileSync(`.runtime/perf/${label}.json`, JSON.stringify(results, null, 2));
console.log('saved .runtime/perf/' + label + '.json');
