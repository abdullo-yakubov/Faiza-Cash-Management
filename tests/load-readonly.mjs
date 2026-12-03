// Нагрузка только на чтение: node tests/load-readonly.mjs <адрес API> <логин> <пароль> [запросов] [параллельно]
// Запускать на отдельной учебной базе.
import os from 'node:os';
const [base, login, password, total = '400', parallel = '20'] = process.argv.slice(2);
const session = await fetch(base + '/api/auth/login', {method: 'POST', headers: {'Content-Type': 'application/json'}, body: JSON.stringify({login, password})});
if (!session.ok) throw new Error('Вход не выполнен: ' + session.status);
const headers = {Authorization: 'Bearer ' + (await session.json()).accessToken};
const get = async path => {const response = await fetch(base + '/api' + path, {headers}); await response.arrayBuffer(); return response.ok;};
const boxes = await (await fetch(base + '/api/cashboxes', {headers})).json();
const to = new Date().toISOString().slice(0, 10), from = new Date(Date.now() - 30 * 864e5).toISOString().slice(0, 10), period = `cashboxId=${boxes[0].id}&from=${from}&to=${to}`;
console.log(`${os.cpus()[0].model}, ${os.cpus().length} потоков, ${Math.round(os.totalmem() / 2 ** 30)} ГБ, Node ${process.version}; ${total} запросов по ${parallel} параллельно`);
for (const path of [`/dashboard?from=${from}&to=${to}`, `/reports/cashbook?${period}`, `/operations?${period}&pageSize=25`]) {
  await get(path);
  const times = [];
  let next = 0, failed = 0;
  await Promise.all(Array.from({length: Number(parallel)}, async () => {
    while (next++ < Number(total)) {
      const started = performance.now();
      if (!await get(path)) failed++;
      times.push(performance.now() - started);
    }
  }));
  times.sort((a, b) => a - b);
  const at = share => times[Math.ceil(times.length * share) - 1].toFixed(0);
  console.log(`${path.split('?')[0]}: p50 ${at(0.5)} мс, p95 ${at(0.95)} мс, ошибок ${failed}`);
  if (failed) process.exitCode = 1;
}
