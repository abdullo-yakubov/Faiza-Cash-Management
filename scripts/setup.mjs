// Подготовка рабочего места: проверка инструментов, зависимости и сборка. Базы данных не трогает.
import fs from 'node:fs';
import {spawnSync} from 'node:child_process';

const shell = process.platform === 'win32';
const run = (command, args, options = {}) => {
  const result = spawnSync(command, args, {stdio: 'inherit', shell, ...options});
  if (result.status !== 0) { console.error(`Ошибка: ${command} ${args.join(' ')}`); process.exit(result.status || 1); }
};
const version = (command, args) => spawnSync(command, args, {encoding: 'utf8', shell}).stdout?.trim();

const dotnet = version('dotnet', ['--version']);
const node = process.versions.node;
console.log(`.NET SDK: ${dotnet || 'не найден'}; Node.js: ${node}`);
if (!dotnet) { console.error('Установите .NET SDK из backend/global.json.'); process.exit(1); }
if (Number(node.split('.')[0]) < 22) { console.error('Нужен Node.js 22 или новее.'); process.exit(1); }
const pgBin = process.env.FAIZA_PG_BIN || 'C:/Program Files/PostgreSQL/18/bin';
console.log('PostgreSQL client tools: ' + (fs.existsSync(pgBin) ? pgBin : 'не найдены (нужны для резервного копирования и тестов)'));

run('npm', ['--prefix', 'frontend', 'ci']);
run('npm', ['--prefix', 'tests/e2e', 'ci']);
run('dotnet', ['build', 'backend/FaizaDistribution.sln', '--nologo']);

if (!fs.existsSync('.runtime/local.json'))
  console.log('\nЛокальная конфигурация не найдена. Создайте отдельные базы командой\n  node scripts/configure-local.mjs\n(пароль администратора PostgreSQL передаётся через стандартный ввод). Затем: npm run dev');
else console.log('\nГотово. Запуск: npm run dev');
