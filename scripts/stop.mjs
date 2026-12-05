// Останавливает только процессы, запущенные npm run dev (PID из .runtime/dev-pids.json).
// С флагом --db также останавливает отдельный кластер PostgreSQL из .runtime/postgres.json. Данные не удаляются.
import fs from 'node:fs';
import path from 'node:path';
import {spawnSync} from 'node:child_process';

const pidsFile = path.resolve('.runtime/dev-pids.json');
const pids = fs.existsSync(pidsFile) ? JSON.parse(fs.readFileSync(pidsFile, 'utf8')) : {};
for (const [name, pid] of Object.entries(pids)) {
  // taskkill /T завершает дерево процесса (dotnet run → API, node → vite).
  const result = process.platform === 'win32'
    ? spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], {encoding: 'utf8'})
    : spawnSync('kill', ['-TERM', '-' + pid], {encoding: 'utf8'});
  console.log(`${name} (${pid}): ${result.status === 0 ? 'остановлен' : 'уже не работает'}`);
}
if (fs.existsSync(pidsFile)) fs.rmSync(pidsFile);

const pgConfig = path.resolve('.runtime/postgres.json');
if (process.argv.includes('--db') && fs.existsSync(pgConfig)) {
  const pg = JSON.parse(fs.readFileSync(pgConfig, 'utf8'));
  // В Git Bash переменная называется COMSPEC: без удаления всех вариантов регистра обёртка не применяется.
const env = pg.comspec ? {...Object.fromEntries(Object.entries(process.env).filter(([k]) => k.toLowerCase() !== 'comspec')), ComSpec: pg.comspec} : process.env;
  const result = spawnSync(path.join(pg.bin, 'pg_ctl.exe'), ['-D', pg.data, '-m', 'fast', 'stop'], {env, encoding: 'utf8'});
  console.log('PostgreSQL: ' + (result.status === 0 ? 'остановлен' : 'не был запущен'));
}
