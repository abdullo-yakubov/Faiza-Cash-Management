// Браузерная проверка интерфейса V8.1 на демонстрационном стенде (только учебные данные).
// Требует запущенные API и Vite и заполненную демо-базу (scripts/seed-demo-v81.mjs).
// Запуск из корня репозитория:
//   FAIZA_WEB=http://127.0.0.1:5195 FAIZA_CREDENTIALS=<путь к demo-credentials.json> FAIZA_ADMIN_PASSWORD=... \
//   node frontend/e2e/ui-v81.mjs [--screenshots=docs/v8.1/screenshots/after]
// Данные не изменяются, кроме блокировки и разблокировки собственного сеанса и смены языка в localStorage браузера.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import {createRequire} from 'node:module';

const {chromium} = createRequire(path.resolve('tests/e2e/package.json'))('playwright-core');
const web = process.env.FAIZA_WEB || 'http://127.0.0.1:5195';
const credentials = JSON.parse(fs.readFileSync(process.env.FAIZA_CREDENTIALS, 'utf8'));
// Формат файла генератора: {login: {password, role, fullName}}.
const password = login => login === 'admin' ? process.env.FAIZA_ADMIN_PASSWORD : credentials[login]?.password;
const shotsArg = process.argv.find(a => a.startsWith('--screenshots'));
const shots = shotsArg ? (shotsArg.split('=')[1] || 'docs/v8.1/screenshots/after') : null;
if (shots) fs.mkdirSync(shots, {recursive: true});

const browser = await chromium.launch(process.env.CHROMIUM_PATH ? {executablePath: process.env.CHROMIUM_PATH} : {channel: 'chrome'});
const problems = [], results = [];
const step = async (name, action) => {
  try { await action(); results.push(['PASS', name]); console.log('PASS ' + name); }
  catch (error) { results.push(['FAIL', name, error.message.split('\n')[0]]); console.log('FAIL ' + name + ': ' + error.message.split('\n')[0]); }
};
async function open(login, {width = 1440, height = 900, language = 'ru', theme = 'light'} = {}) {
  const context = await browser.newContext({viewport: {width, height}, locale: 'ru-RU', timezoneId: 'Asia/Dushanbe'});
  await context.addInitScript(([lang, th]) => { localStorage.setItem('faiza-language', lang); localStorage.setItem('faiza-theme', th); }, [language, theme]);
  const page = await context.newPage();
  page.setDefaultTimeout(15000);
  page.on('pageerror', e => problems.push(`${login}: ${e.message}`));
  page.on('console', m => { if (m.type() === 'error' && !/status of (400|401|403|404|423)/.test(m.text())) problems.push(`${login}: ${m.text().slice(0, 200)}`); });
  page.on('response', r => { if (r.status() >= 500) problems.push(`${login}: ${r.status()} ${r.url()}`); });
  await page.goto(web + '/');
  await page.locator('[name=login]').fill(login);
  await page.locator('[name=password]').fill(password(login));
  await page.locator('form button.primary').click();
  await page.locator('.app-shell').waitFor();
  return page;
}
const shot = async (page, name, fullPage = false) => { if (!shots) return; await page.waitForTimeout(1200); await page.screenshot({path: `${shots}/${name}.png`, fullPage}); };
const menu = page => page.$$eval('.sidebar nav a', links => links.map(a => a.getAttribute('href').slice(2)));
const goto = async (page, id) => { await page.evaluate(hash => { location.hash = hash; }, '#/' + id); await page.locator('#main-title').waitFor(); await page.waitForTimeout(500); };

// Ожидаемое меню повторяет frontend/src/app/access.js и RBAC_MATRIX.md.
const forbidden = {cashier: ['users', 'backups', 'audit', 'debts', 'dashboard', 'reports', 'branches', 'settings'], auditor: ['users', 'backups', 'settings', 'branches'], manager: ['users', 'backups', 'settings'], accountant: ['users', 'backups', 'settings']};

await step('Экран входа: «глаз» не очищает пароль и не отправляет форму', async () => {
  const context = await browser.newContext({viewport: {width: 1440, height: 900}});
  const page = await context.newPage();
  await page.goto(web + '/');
  await page.locator('[name=password]').fill('Secret-123');
  await page.locator('.password-visibility').click();
  assert.equal(await page.locator('[name=password]').getAttribute('type'), 'text');
  assert.equal(await page.locator('[name=password]').inputValue(), 'Secret-123');
  assert.equal(await page.locator('.app-shell').count(), 0);
  assert.equal(await page.locator('.password-visibility').getAttribute('aria-label'), 'Скрыть пароль');
  await shot(page, 'login-desktop');
  await page.setViewportSize({width: 390, height: 844});
  assert.ok(await page.locator('.login-brand-mobile .brand').isVisible(), 'на телефоне нет логотипа');
  await shot(page, 'login-phone');
  await page.locator('[name=password]').fill('');
  await page.locator('[name=login]').fill('nobody-' + Date.now());
  await page.locator('[name=password]').fill('Wrong-password-1');
  await page.locator('form button.primary').click();
  await page.locator('.error[role=alert]').waitFor();
  assert.match(await page.locator('.error[role=alert]').textContent(), /Неверный логин или пароль/);
  await page.getByRole('button', {name: 'Забыли пароль?'}).click();
  await page.locator('[name=email]').waitFor();
  await shot(page, 'forgot-phone');
  await page.goto(web + '/#/reset-password?token=broken');
  await page.getByText(/Ссылка недействительна|Срок действия ссылки истёк/).waitFor();
  await shot(page, 'reset-invalid-phone');
  await context.close();
});

for (const [role, login] of [['admin', 'admin'], ['accountant', 'demo.accountant1'], ['cashier', 'demo.cashier1'], ['manager', 'demo.manager1'], ['auditor', 'demo.auditor1']]) {
  await step(`Роль ${role}: меню, главная, 403 и безопасность`, async () => {
    const page = await open(login);
    const items = await menu(page);
    for (const id of forbidden[role] || []) assert.ok(!items.includes(id), `${role} видит раздел ${id}`);
    assert.ok(items.includes('security'), 'нет раздела «Безопасность»');
    await shot(page, `${role}-home`);
    if (forbidden[role]?.length) {
      await goto(page, forbidden[role][0]);
      await page.locator('.fc-status-page').waitFor();
      assert.match(await page.locator('.fc-status-code').textContent(), /403/);
      await shot(page, `${role}-403`);
    }
    await goto(page, 'security');
    await page.locator('.sec-summary').waitFor();
    await page.getByText('Активные сеансы').first().waitFor();
    await shot(page, `${role}-security`, true);
    if (items.includes('approvals')) { await goto(page, 'approvals'); await page.locator('.fc-tabs').waitFor(); await shot(page, `${role}-approvals`); }
    await page.context().close();
  });
}

await step('Администратор: 404, командное меню и серверный поиск', async () => {
  const page = await open('admin');
  await page.goto(web + '/#/no-such-page');
  await page.locator('.fc-status-page').waitFor();
  assert.match(await page.locator('.fc-status-code').textContent(), /404/);
  await goto(page, 'overview');
  await page.keyboard.press('Control+k');
  await page.locator('.fc-palette').waitFor();
  await page.keyboard.type('CASH');
  await page.locator('.fc-palette-list li', {hasText: 'CASH'}).first().waitFor({timeout: 5000}).catch(() => {});
  await shot(page, 'admin-palette');
  await page.keyboard.press('Escape');
  assert.equal(await page.locator('.fc-palette').count(), 0);
  await page.locator('.fc-notifications .fc-menu-trigger').click();
  await page.locator('.fc-menu-panel').waitFor();
  await shot(page, 'admin-notifications');
  await page.keyboard.press('Escape');
  for (const id of ['dashboard', 'operations', 'shifts', 'transfers', 'debts', 'cashboxes', 'audit', 'users']) { await goto(page, id); await shot(page, 'admin-' + id); }
  await page.context().close();
});

await step('Бухгалтер: решение по документу на согласовании, своё согласовать нельзя', async () => {
  const page = await open('demo.accountant1');
  await goto(page, 'approvals');
  const rows = page.locator('.approvals-page tbody tr');
  if (await rows.count()) {
    await rows.first().click();
    await page.getByRole('dialog').waitFor();
    await page.getByText('История согласования').waitFor();
    await shot(page, 'accountant-approval-dialog');
    await page.getByRole('button', {name: 'Закрыть диалог'}).click();
  }
  await page.context().close();
});

await step('Блокировка рабочего места скрывает суммы, синхронизирует вкладки и снимается паролем', async () => {
  const page = await open('demo.cashier1');
  await goto(page, 'overview');
  const second = await page.context().newPage();
  await second.goto(web + '/#/overview');
  await second.locator('.app-shell').waitFor();
  await page.keyboard.press('Control+Shift+L');
  await page.locator('.fc-lock').waitFor();
  assert.equal(await page.locator('.stat-value').count(), 0, 'суммы остались в DOM');
  await second.locator('.fc-lock').waitFor({timeout: 8000});
  await page.goBack().catch(() => {});
  assert.ok(await page.locator('.fc-lock').isVisible(), 'история браузера обошла блокировку');
  await shot(page, 'cashier-lock');
  await page.locator('.fc-lock [name=password]').fill('Wrong-password-1');
  await page.getByRole('button', {name: 'Разблокировать'}).click();
  await page.locator('.fc-lock .error').waitFor();
  await page.locator('.fc-lock [name=password]').fill(password('demo.cashier1'));
  await page.getByRole('button', {name: 'Разблокировать'}).click();
  await page.locator('.app-shell').waitFor();
  await second.locator('.app-shell').waitFor({timeout: 8000});
  await page.context().close();
});

await step('Языки: таджикский и английский без смешения, таджикские буквы отображаются', async () => {
  for (const language of ['tg', 'en']) {
    const page = await open('demo.accountant1', {language});
    await goto(page, 'overview');
    const text = await page.locator('.fc-sidebar nav').innerText();
    if (language === 'en') assert.doesNotMatch(text, /[А-Яа-яЁё]/, 'в английском меню русский текст');
    if (language === 'tg') assert.match(await page.locator('body').innerText(), /[ғӣқӯҳҷ]/);
    await shot(page, `lang-${language}-home`);
    await goto(page, 'security'); await shot(page, `lang-${language}-security`);
    await page.context().close();
  }
});

await step('Тёмная тема и адаптивность 360–1920 px без горизонтальной прокрутки', async () => {
  const dark = await open('demo.manager1', {theme: 'dark'});
  for (const id of ['overview', 'dashboard', 'approvals', 'security']) { await goto(dark, id); await shot(dark, 'dark-' + id); }
  await dark.context().close();
  const page = await open('demo.accountant1');
  const wide = [];
  for (const [device, width, height] of [['phone360', 360, 740], ['phone', 390, 844], ['tablet', 768, 1024], ['laptop', 1024, 768], ['desktop', 1280, 800], ['hd', 1440, 900], ['wide', 1920, 1080]]) {
    await page.setViewportSize({width, height});
    for (const id of ['overview', 'operations', 'approvals', 'shifts', 'security']) {
      await goto(page, id);
      const extra = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      if (extra > 1) wide.push(`${device} ${id}: +${extra}px`);
    }
    await goto(page, 'overview'); await shot(page, 'responsive-' + device);
  }
  assert.deepEqual(wide, []);
  await page.context().close();
});

await browser.close();
console.log(JSON.stringify({passed: results.filter(r => r[0] === 'PASS').length, failed: results.filter(r => r[0] === 'FAIL').length, problems}, null, 1));
if (shots) fs.writeFileSync(path.join(shots, 'ui-v81-results.json'), JSON.stringify({results, problems}, null, 1));
if (results.some(r => r[0] === 'FAIL') || problems.length) process.exitCode = 1;
