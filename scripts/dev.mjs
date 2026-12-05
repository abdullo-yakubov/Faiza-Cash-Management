// Единый локальный запуск: PostgreSQL (если настроен отдельный кластер), API и интерфейс.
// Базы данных не создаёт и не сбрасывает: API только применяет новые миграции.
import fs from 'node:fs';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';

const runtime = path.resolve('.runtime');
const local = path.join(runtime, 'local.json');
const pidsFile = path.join(runtime, 'dev-pids.json');
// Порты меняются переменными FAIZA_API_PORT и FAIZA_WEB_PORT, если 5080/5173 заняты другими программами.
const apiPort = process.env.FAIZA_API_PORT || '5080', webPort = process.env.FAIZA_WEB_PORT || '5173';
const apiUrl = `http://localhost:${apiPort}`, webUrl = `http://127.0.0.1:${webPort}`;
if (!fs.existsSync(local)) {
  console.error('Нет .runtime/local.json. Выполните npm run setup и node scripts/configure-local.mjs (см. README).');
  process.exit(1);
}

async function up(url) {
  try { return (await fetch(url, {signal: AbortSignal.timeout(2000)})).ok; } catch { return false; }
}
// На порту может отвечать чужой сервис: /health FAIZA возвращает {status: 'ok', utc}.
async function faizaApi(url) {
  try { const r = await fetch(url + '/health', {signal: AbortSignal.timeout(2000)}); const body = r.ok ? await r.json() : null; return body?.status === 'ok' && 'utc' in body; } catch { return false; }
}
async function wait(url, seconds, what) {
  for (let i = 0; i < seconds; i++) { if (await up(url)) return; await new Promise(r => setTimeout(r, 1000)); }
  throw new Error(`${what} не ответил за ${seconds} с. Журнал: .runtime/`);
}

// Отдельный кластер PostgreSQL описан в .runtime/postgres.json ({"bin": ..., "data": ..., "comspec": ...}).
const pgConfig = path.join(runtime, 'postgres.json');
if (fs.existsSync(pgConfig)) {
  const pg = JSON.parse(fs.readFileSync(pgConfig, 'utf8'));
  const ctl = path.join(pg.bin, 'pg_ctl.exe');
  // В Git Bash переменная называется COMSPEC: без удаления всех вариантов регистра обёртка не применяется.
const env = pg.comspec ? {...Object.fromEntries(Object.entries(process.env).filter(([k]) => k.toLowerCase() !== 'comspec')), ComSpec: pg.comspec} : process.env;
  if (spawnSync(ctl, ['-D', pg.data, 'status'], {env}).status !== 0) {
    console.log('Запуск PostgreSQL…');
    // pg_ctl оставляет postgres работать в фоне; дескрипторы не наследуются, чтобы этот процесс мог завершиться.
    const started = spawnSync(ctl, ['-D', pg.data, '-l', path.join(path.dirname(pg.data), 'postgres.log'), '-w', 'start'], {env, stdio: 'ignore', timeout: 60000});
    if (started.status !== 0) { console.error('PostgreSQL не запустился. Журнал: ' + path.join(path.dirname(pg.data), 'postgres.log')); process.exit(1); }
  }
}

const pids = fs.existsSync(pidsFile) ? JSON.parse(fs.readFileSync(pidsFile, 'utf8')) : {};
const alive = pid => { try { process.kill(pid, 0); return true; } catch { return false; } };

if (await faizaApi(apiUrl)) console.log('API уже работает: ' + apiUrl);
else if (await up(apiUrl + '/health')) { console.error(`Порт ${apiPort} занят другой программой. Укажите свободный: FAIZA_API_PORT=5090 npm run dev`); process.exit(1); }
else {
  const build = spawnSync('dotnet', ['build', 'backend/src/FaizaDistribution.Api', '--nologo', '-v', 'q'], {stdio: 'inherit'});
  if (build.status !== 0) process.exit(build.status || 1);
  const settings = JSON.parse(fs.readFileSync(local, 'utf8'));
  settings.Logs__Directory = path.join(runtime, 'logs');
  settings.ASPNETCORE_URLS = apiUrl;
  const log = fs.openSync(path.join(runtime, 'api.log'), 'a');
  const api = spawn('dotnet', ['run', '--no-build', '--project', 'backend/src/FaizaDistribution.Api'],
    {env: {...process.env, ...settings}, stdio: ['ignore', log, log], detached: true, windowsHide: true});
  api.unref();
  pids.api = api.pid;
  await wait(apiUrl + '/health', 120, 'API');
  console.log('API: ' + apiUrl + ' (журнал .runtime/api.log)');
}

if (await up(webUrl)) console.log('Интерфейс уже работает: ' + webUrl);
else {
  if (pids.web && alive(pids.web)) console.log('Интерфейс запускается…');
  const log = fs.openSync(path.join(runtime, 'web.log'), 'a');
  const vite = spawn(process.execPath, ['node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', webPort, '--strictPort', '--configLoader', 'runner'],
    {cwd: 'frontend', env: {...process.env, API_PROXY: apiUrl}, stdio: ['ignore', log, log], detached: true, windowsHide: true});
  vite.unref();
  pids.web = vite.pid;
  await wait(webUrl, 60, 'Интерфейс');
}
fs.writeFileSync(pidsFile, JSON.stringify(pids, null, 2));
console.log(`\nFAIZA Distribution Company открыта по адресу ${webUrl}\nДемо-сотрудники: FAIZA_DEMO=1 node scripts/seed-demo-v81.mjs, пароли — .runtime/demo-credentials.json\nОстановка: npm run stop`);
