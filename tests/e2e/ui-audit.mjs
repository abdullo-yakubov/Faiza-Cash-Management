// Браузерный аудит интерфейса (V10, A01.9): все доступные страницы на ширинах 360–1920 px в светлой и тёмной темах.
// Проверяет горизонтальное переполнение, ошибки консоли, неуспешные запросы, видимость фокуса и подписи кнопок.
// Серверы не запускает: укажите уже работающий Vite (с прокси на API с демо-данными).
//   node tests/e2e/ui-audit.mjs --web=http://127.0.0.1:5292 --label=after [--credentials=.runtime/demo-credentials.json]
// Скриншоты: docs/v10/agent-01/screenshots/<label>/, отчёт: docs/v10/agent-01/ui-audit-<label>.json.
import fs from 'node:fs';
import path from 'node:path';
import {chromium} from 'playwright-core';

const arg = name => process.argv.find(x => x.startsWith('--' + name + '='))?.split('=').slice(1).join('=');
const web = arg('web') || 'http://127.0.0.1:5292';
const label = arg('label') || 'after';
const credentials = JSON.parse(fs.readFileSync(arg('credentials') || '.runtime/demo-credentials.json', 'utf8'));
const out = path.resolve('docs/v10/agent-01/screenshots', label);
fs.mkdirSync(out, {recursive: true});

const widths = [360, 390, 768, 1024, 1440, 1920];
const themes = ['light', 'dark'];
// Снимки сохраняются только для ключевых экранов, чтобы не раздувать репозиторий; проверки идут по всей матрице.
const shotPages = new Set(['login', 'overview', 'company', 'partners', 'operations', 'dashboard']);
const shotWidths = new Set([390, 1440]);

const executable = [process.env.CHROME_PATH, 'C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Google/Chrome/Application/chrome.exe', '/usr/bin/google-chrome']
  .filter(Boolean).find(file => fs.existsSync(file));
const browser = await chromium.launch({executablePath: executable, headless: true});
const results = [];
const ignoredConsole = [/Download the React DevTools/];

async function audit(page, name, width, theme, problems) {
  await page.setViewportSize({width, height: width < 768 ? 800 : 900});
  await page.waitForTimeout(250);
  const info = await page.evaluate(() => {
    const doc = document.documentElement;
    const unlabeled = [...document.querySelectorAll('button, a[href]')].filter(el => {
      const box = el.getBoundingClientRect();
      if (!box.width || !box.height || getComputedStyle(el).visibility === 'hidden') return false;
      return !(el.getAttribute('aria-label') || el.getAttribute('title') || el.textContent.trim());
    }).map(el => el.outerHTML.slice(0, 80));
    const wide = [...document.querySelectorAll('body *')].filter(el => {
      const box = el.getBoundingClientRect();
      return box.right > doc.clientWidth + 1 && getComputedStyle(el).position !== 'fixed' && !el.closest('.table-scroll, .fc-scroll-x, [data-scroll-x]');
    }).slice(0, 3).map(el => el.tagName.toLowerCase() + (el.className && typeof el.className === 'string' ? '.' + el.className.split(' ').join('.') : ''));
    return {overflow: doc.scrollWidth - doc.clientWidth, unlabeled, wide};
  });
  const entry = {page: name, width, theme, overflow: info.overflow > 1 ? info.overflow : 0, wide: info.overflow > 1 ? info.wide : [], unlabeled: info.unlabeled, console: [...problems.console], failed: [...problems.failed]};
  results.push(entry);
  if (shotPages.has(name) && shotWidths.has(width)) await page.screenshot({path: path.join(out, `${name}-${width}-${theme}.png`), fullPage: false});
  problems.console.length = 0; problems.failed.length = 0;
}

async function session(login, theme) {
  const context = await browser.newContext({locale: 'ru-RU', reducedMotion: 'reduce'});
  await context.addInitScript(value => { localStorage.setItem('faiza-theme', value); localStorage.setItem('faiza-language', 'ru'); }, theme);
  const page = await context.newPage();
  const problems = {console: [], failed: []};
  page.on('console', m => { if (m.type() === 'error' && !ignoredConsole.some(r => r.test(m.text()))) problems.console.push(m.text().slice(0, 200)); });
  page.on('pageerror', e => problems.console.push('pageerror: ' + e.message.slice(0, 200)));
  page.on('response', r => { if (r.status() >= 500 || (r.status() >= 400 && ![401].includes(r.status()) && r.url().includes('/api/'))) problems.failed.push(r.status() + ' ' + new URL(r.url()).pathname); });
  page.on('requestfailed', r => { if (!/ERR_ABORTED/.test(r.failure()?.errorText || '')) problems.failed.push('failed ' + new URL(r.url()).pathname); });
  await page.goto(web);
  await page.locator('[name=login]').waitFor();
  if (login === 'demo.admin1') for (const width of widths) await audit(page, 'login', width, theme, problems);
  await page.locator('[name=login]').fill(login);
  await page.locator('[name=password]').fill(credentials[login].password);
  await page.locator('button.primary').click();
  await page.locator('.sidebar').waitFor({timeout: 20000});
  const pages = await page.evaluate(() => [...document.querySelectorAll('.sidebar nav a[href^="#/"]')].map(a => a.getAttribute('href').slice(2)));
  return {context, page, problems, pages};
}

for (const theme of themes) {
  const admin = await session('demo.admin1', theme);
  for (const name of admin.pages) {
    await admin.page.goto(web + '/#/' + name);
    await admin.page.locator('#main-title').waitFor();
    await admin.page.waitForLoadState('networkidle').catch(() => {});
    await admin.page.waitForTimeout(400);
    for (const width of widths) await audit(admin.page, name, width, theme, admin.problems);
  }
  // Клавиатура: Tab из начала страницы должен давать видимый фокус.
  await admin.page.setViewportSize({width: 1440, height: 900});
  await admin.page.goto(web + '/#/overview');
  await admin.page.locator('#main-title').waitFor();
  await admin.page.keyboard.press('Tab');
  const focus = await admin.page.evaluate(() => { const el = document.activeElement; const s = getComputedStyle(el); return {tag: el.tagName, text: el.textContent.trim().slice(0, 40), outline: s.outlineStyle !== 'none' || s.boxShadow !== 'none'}; });
  results.push({page: 'keyboard', theme, focus});
  await admin.context.close();
}

// RBAC: кассир видит только свои разделы.
const cashier = await session('demo.cashier1', 'light');
results.push({page: 'rbac', role: 'cashier', visible: cashier.pages});
await cashier.context.close();
await browser.close();

const problems = results.filter(r => r.overflow || r.console?.length || r.failed?.length || r.unlabeled?.length);
fs.writeFileSync(path.resolve('docs/v10/agent-01', `ui-audit-${label}.json`), JSON.stringify({web, label, date: new Date().toISOString(), checks: results.length, problems, rbac: results.filter(r => r.page === 'rbac'), keyboard: results.filter(r => r.page === 'keyboard')}, null, 2));
console.log(`Проверок: ${results.length}. С замечаниями: ${problems.length}.`);
for (const p of problems.slice(0, 40)) console.log(`${p.page} ${p.width} ${p.theme}: overflow=${p.overflow} ${p.wide?.join(',') || ''} console=${p.console.length} failed=${p.failed.join(',')} unlabeled=${p.unlabeled.length}`);
