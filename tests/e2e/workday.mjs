// Рабочий день кассира в настоящем браузере: API, Vite и пустая база <имя>_test.
// Запуск: (cd tests/e2e && npm ci), затем node tests/e2e/workday.mjs [--screenshots]
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import {spawn, spawnSync} from 'node:child_process';
import {chromium} from 'playwright-core';
import {loadConfig, pgBin, pgTool} from '../support/environment.mjs';

const cfg = loadConfig();
cfg.ConnectionStrings__CashDb = cfg.ConnectionStrings__CashDb.replace(/Database=([^;]+)/, 'Database=$1_test');
const fields = Object.fromEntries(cfg.ConnectionStrings__CashDb.split(';').filter(Boolean).map(x => x.split('=')));
assert.match(fields.Database, /^faiza_[a-z0-9]+_test$/);
const password = crypto.randomBytes(12).toString('hex') + 'Aa1', web = 'http://127.0.0.1:5183';
Object.assign(cfg, {ASPNETCORE_URLS: 'http://127.0.0.1:5081', ASPNETCORE_ENVIRONMENT: 'Test', Seed__AdminLogin: 'admin', Seed__AdminPassword: crypto.randomBytes(12).toString('hex') + 'Aa1',
  Jwt__Issuer: 'FaizaCash', Jwt__Audience: 'FaizaCash', Frontend__Origins: web, Logs__Directory: '.runtime/test-logs',
  ConnectionStrings__RestoreTest: cfg.ConnectionStrings__CashDb.replace(/Database=([^;]+)_test/, 'Database=$1_restore'), Backups__Directory: path.resolve('.runtime/e2e-backups'),
  Backups__EncryptionKey: crypto.randomBytes(32).toString('base64'), ...(pgBin ? {Backups__PostgresBin: pgBin} : {})});
fs.mkdirSync('.runtime', {recursive: true});
const lock = '.runtime/database-tests.lock';
fs.closeSync(fs.openSync(lock, 'wx'));
const children = [];
process.on('exit', () => {fs.rmSync(lock, {force: true}); children.forEach(x => x.kill());});
const reset = spawnSync(pgTool('psql'), ['-h', '127.0.0.1', '-U', fields.Username, '-d', fields.Database, '-w', '-v', 'ON_ERROR_STOP=1'],
  {env: {...process.env, PGPASSWORD: fields.Password}, input: 'DROP SCHEMA public CASCADE; CREATE SCHEMA public;', encoding: 'utf8'});
assert.equal(reset.status, 0, reset.stderr);
const log = fs.openSync('.runtime/e2e-server.log', 'w');
const run = (command, args, options) => children.push(spawn(command, args, {stdio: ['ignore', log, log], ...options}));
run('dotnet', [(process.env.FAIZA_API_DLL||'backend/src/FaizaDistribution.Api/bin/Debug/net10.0/FaizaDistribution.Api.dll')], {env: {...process.env, ...cfg}});
run(process.execPath, ['node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', '5183', '--strictPort', '--configLoader', 'runner'], {cwd: 'frontend', env: {...process.env, API_PROXY: 'http://127.0.0.1:5081'}});
async function ready(url) {
  for (let i = 0; i < 160; i++) {
    try {if ((await fetch(url)).ok) return;} catch {}
    await new Promise(resolve => setTimeout(resolve, 250));
  }
  throw new Error(url + ' не отвечает, см. .runtime/e2e-server.log');
}

const browser = await (async () => {
  await Promise.all([ready('http://127.0.0.1:5081/health'), ready(web)]);
  return chromium.launch(process.env.CHROMIUM_PATH ? {executablePath: process.env.CHROMIUM_PATH} : {channel: 'chrome'});
})();
const newPage = async () => (await browser.newContext({viewport: {width: 1440, height: 900}, locale: 'ru-RU', timezoneId: 'Asia/Dushanbe'})).newPage();
const page = await newPage();
page.setDefaultTimeout(15000);
const problems = [];
page.on('pageerror', error => problems.push(error.message));
page.on('response', response => {if (response.status() >= 500) problems.push(response.status() + ' ' + response.url());});

const pick = async (select, text) => {const option = select.locator('option', {hasText: text}).first(); await option.waitFor({state: 'attached'}); await select.selectOption(await option.getAttribute('value'));};
let current = '';
const step = async (name, action) => {current = name; await action(); console.log('PASS ' + name);};
const open = async id => {await page.locator(`.sidebar a[href="#/${id}"]`).click(); await page.waitForFunction(() => !document.querySelector('.v5-skeleton'));};
const button = (name, scope = page) => scope.getByRole('button', {name, exact: true});
const dialog = page.getByRole('dialog');
const save = async () => {await button('Сохранить', dialog).click(); await dialog.waitFor({state: 'detached'});};
const see = text => page.getByText(text).first().waitFor();
const add = async (section, values) => {
  await open(section);
  await button(({users: 'Добавить сотрудника', cashboxes: 'Добавить кассу'})[section] || 'Добавить').click();
  for (const [name, value] of Object.entries(values)) {
    const field = dialog.locator(`[name=${name}]`);
    if (Array.isArray(value)) {for (const role of await field.all()) await role.setChecked(value.includes(await role.getAttribute('value')));}
    else if (await field.evaluate(x => x.tagName) === 'SELECT') await field.selectOption(value); else await field.fill(value);
  }
  await save();
  await see(values.name || values.fullName);
};
const document = async (title, amount, category, party) => {
  await open('operations');
  await button(title).click();
  await dialog.locator('[name=amount]').fill(amount);
  await dialog.locator('[name=categoryId]').selectOption({label: category});
  if (party) await dialog.locator('[name=counterpartyId]').selectOption({label: party});
  await dialog.locator('[name=description]').fill('Проверка рабочего дня');
  await button('Создать черновик', dialog).click();
  await button('Провести', dialog).click();
  await button('Подтвердить проведение', dialog).click();
  await dialog.getByText('Проведено', {exact: true}).waitFor();
  await button('Закрыть диалог', dialog).click();
};

try {
  await step('Вход и обязательная смена пароля', async () => {
    await page.goto(web);
    await page.locator('[name=login]').fill('admin');
    await page.locator('[name=password]').fill(cfg.Seed__AdminPassword);
    await page.locator('button.primary').click();
    const inputs = page.locator('form input');
    await inputs.nth(1).waitFor();
    await page.waitForFunction(() => document.querySelectorAll('form input').length >= 2 && !document.querySelector('[name=login]'));
    await inputs.nth(0).fill(cfg.Seed__AdminPassword);
    for (let i = 1; i < await inputs.count(); i++) await inputs.nth(i).fill(password);
    await page.locator('form button.primary').click();
    await page.locator('.sidebar').waitFor();
  });
  await step('Касса, справочники и начальный остаток', async () => {
    await add('cashboxes', {name: 'Главная касса', code: 'MAIN', branchId: {label: 'Филиал Душанбе'}});
    await button('Задать начальный остаток').click();
    await dialog.locator('input[type=number]').fill('1000');
    await save();
    await see('Начальный остаток: 1 000,00 TJS');
    await add('categories', {name: 'Выручка', type: 'income'});
    await add('categories', {name: 'Хозяйственные расходы', type: 'expense'});
    await add('counterparties', {name: 'Магазин Сомон', kind: 'client'});
  });
  await step('Открытие смены сверяет сумму', async () => {
    await open('shifts');
    await page.getByLabel('Начальный остаток').fill('999');
    await button('Открыть смену').click();
    await see('Сумма при открытии не совпадает');
    await page.getByLabel('Начальный остаток').fill('1000');
    await button('Открыть смену').click();
    await see('Текущая смена');
  });
  await step('Приход и расход проводятся и меняют остаток', async () => {
    await document('Новый приход', '500,50', 'Выручка');
    await document('Новый расход', '200', 'Хозяйственные расходы');
    await open('reports');
    await see('1 300,50');
  });
  await step('Задолженность создаётся и отменяется с причиной', async () => {
    await open('debts');
    await button('Создать задолженность').click();
    const form = page.locator('form.v5-form');
    await form.getByLabel('Контрагент').selectOption({label: 'Магазин Сомон'});
    await form.getByLabel('Номер документа').fill('ЗАКАЗ-1');
    await form.locator('input[type=number]').fill('300');
    await button('Сохранить', form).click();
    await see('Задолженность создана.');
    await button('Магазин Сомон').click();
    await button('Отменить задолженность').click();
    await dialog.locator('textarea').fill('Учебная отмена');
    await button('Подтвердить отмену', dialog).click();
    await see('Задолженность отменена.');
  });
  await step('Филиал, вторая касса, сотрудники и доступ', async () => {
    await open('branches');
    await button('Добавить филиал').click();
    for (const [index, value] of ['E2E', 'Учебный филиал', 'Душанбе'].entries()) await dialog.locator('input:not([type=checkbox])').nth(index).fill(value);
    await save();
    await add('cashboxes', {name: 'Касса учебного филиала', code: 'EDU', branchId: {label: 'Учебный филиал'}, balanceLimit: '5000'});
    await add('users', {fullName: 'Кассир Учебный', login: 'kassir', password: 'Temporary-pass-1', roles: ['cashier']});
    await add('users', {fullName: 'Представитель Учебный', login: 'predstavitel', password: 'Temporary-pass-2', roles: ['manager']});
    await button('Выдать доступ к кассе').click();
    await dialog.locator('[name=userId]').selectOption({label: 'Кассир Учебный'});
    await dialog.locator('[name=cashboxId]').selectOption({label: 'Касса учебного филиала'});
    await save();
  });
  await step('Кассир меняет пароль, открывает смену и видит только свою кассу', async () => {
    const cashier = await newPage();
    cashier.setDefaultTimeout(15000);
    await cashier.goto(web);
    await cashier.locator('[name=login]').fill('kassir');
    await cashier.locator('[name=password]').fill('Temporary-pass-1');
    await cashier.locator('button.primary').click();
    await cashier.waitForFunction(() => document.querySelectorAll('form input').length >= 2 && !document.querySelector('[name=login]'));
    const inputs = cashier.locator('form input');
    await inputs.nth(0).fill('Temporary-pass-1');
    for (let i = 1; i < await inputs.count(); i++) await inputs.nth(i).fill('Cashier-own-pass-1');
    await cashier.locator('form button.primary').click();
    await cashier.locator('.sidebar').waitFor();
    for (const id of ['users', 'backups', 'audit', 'debts']) assert.equal(await cashier.locator(`.sidebar a[href="#/${id}"]`).count(), 0, 'кассиру виден раздел ' + id);
    await cashier.locator('.sidebar a[href="#/shifts"]').click();
    assert.deepEqual((await cashier.getByLabel('Касса', {exact: true}).locator('option').allTextContents()).filter(x => x.includes('Главная')), []);
    await cashier.getByLabel('Начальный остаток').waitFor();
    await cashier.getByText('Остаток по документам').waitFor();
    await button('Открыть смену', cashier).click();
    await cashier.getByText('Текущая смена').waitFor();
    const statuses = await cashier.evaluate(async login => {
      const call = (url, options = {}) => fetch('/api' + url, {...options, headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1', ...options.headers}});
      const {accessToken} = await (await call('/auth/login', {method: 'POST', body: JSON.stringify(login)})).json();
      const result = [];
      for (const url of ['/users', '/backups', '/audit', '/settlements', '/cashboxes/1/balance', '/reports/cashbook?cashboxId=1&from=2026-01-01&to=2026-01-02']) result.push((await call(url, {headers: {Authorization: 'Bearer ' + accessToken}})).status);
      return result;
    }, {login: 'kassir', password: 'Cashier-own-pass-1'});
    assert.deepEqual(statuses, Array(6).fill(403));
    await cashier.context().close();
  });
  await step('Межкассовый перевод меняет остатки обеих касс', async () => {
    await open('transfers');
    await pick(page.locator('form.v5-form select').nth(0), 'Главная касса');
    await pick(page.locator('form.v5-form select').nth(1), 'Касса учебного филиала');
    await page.locator('form.v5-form input[type=number]').fill('100.50');
    await page.locator('form.v5-form textarea').fill('Подкрепление кассы');
    await button('Провести перевод').click();
    await see('проведён.');
    await open('cashboxes');
    await see('1 200,00');
    await see('100,50');
  });
  await step('Долг с ответственным: частичная оплата и полное погашение', async () => {
    await document('Новый приход', '100', 'Выручка', 'Магазин Сомон');
    await document('Новый приход', '200', 'Выручка', 'Магазин Сомон');
    await open('debts');
    await button('Создать задолженность').click();
    const form = page.locator('form.v5-form');
    await form.getByLabel('Контрагент').selectOption({label: 'Магазин Сомон'});
    await form.getByLabel('Ответственный').selectOption({label: 'Представитель Учебный'});
    await form.getByLabel('Номер документа').fill('ЗАКАЗ-2');
    await form.locator('input[type=number]').fill('300');
    await button('Сохранить', form).click();
    await see('Задолженность создана.');
    const row = page.locator('tbody tr', {hasText: 'ЗАКАЗ-2'});
    await row.getByText('Представитель Учебный').waitFor();
    await row.locator('.document-btn').click();
    for (const [amount, state] of [['100', 'Частично оплачена'], ['200', 'Оплачена']]) {
      await button('Внести оплату').click();
      await pick(form.getByLabel('Проведённый документ'), `· ${amount},00`);
      await form.locator('input[type=number]').fill(amount);
      await button('Погасить долг', form).click();
      await row.getByText(state, {exact: true}).waitFor();
    }
    await page.locator('.v5-history').nth(1).waitFor();
  });
  await step('Сторнирование возвращает остаток', async () => {
    await document('Новый приход', '50', 'Выручка');
    await page.locator('tbody tr', {hasText: '50,00'}).filter({hasNotText: '500,50'}).first().locator('.document-btn').click();
    await button('Сторнировать', dialog).click();
    await dialog.locator('[name=reason]').fill('Ошибочный приход');
    await button('Сохранить', dialog).click();
    await button('Провести', dialog).click();
    await button('Подтвердить проведение', dialog).click();
    await dialog.getByText('Проведено', {exact: true}).waitFor();
    await button('Закрыть диалог', dialog).click();
  });
  await step('Кассовая книга совпадает с показателями, PDF и CSV формируются', async () => {
    await open('reports');
    await see('1 500,00');
    for (const [name, head] of [['Скачать PDF', '25504446'], ['Скачать CSV', 'efbbbf']]) {
      const [file] = await Promise.all([page.waitForEvent('download'), button(name).click()]);
      const bytes = fs.readFileSync(await file.path());
      assert.ok(bytes.toString('hex').startsWith(head));
      if (name.endsWith('CSV')) assert.ok(bytes.toString('utf8').trim().endsWith(';1500.00'));
    }
    await open('dashboard');
    await see('1 600,50');
  });
  await step('Резервная копия создаётся и восстанавливается в отдельную базу', async () => {
    await open('backups');
    await button('Создать копию').click();
    await button('Проверить восстановление').first().click();
    await see('восстановлен');
  });
  await step('Закрытие смены с расхождением требует причину', async () => {
    await open('shifts');
    const cashbox = page.locator('.v5-toolbar select');
    await pick(cashbox, 'Главная касса');
    const cashboxId = Number(await cashbox.inputValue());
    await page.getByText('Текущая смена №').waitFor();
    const sessionResponse = await fetch('http://127.0.0.1:5081/api/auth/login', {
      method: 'POST', headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1'},
      body: JSON.stringify({login: 'admin', password})
    });
    assert.equal(sessionResponse.status, 200);
    const {accessToken} = await sessionResponse.json();
    const authorized = {Authorization: `Bearer ${accessToken}`, 'X-Faiza-Request': '1'};
    const balanceResponse = await fetch(`http://127.0.0.1:5081/api/cashboxes/${cashboxId}/balance`, {headers: authorized});
    assert.equal(balanceResponse.status, 200);
    const {balance} = await balanceResponse.json();
    const [whole, fraction] = String(balance).split('.');
    const cents = Number(whole) * 100 + Number(fraction || '0');
    const actual = ((cents >= 50 ? cents - 50 : cents + 50) / 100).toFixed(2);
    await page.getByLabel('Фактический остаток после пересчёта').fill(actual);
    const [mismatchResponse] = await Promise.all([
      page.waitForResponse(response => response.url().endsWith('/close') && response.request().method() === 'POST'),
      button('Закрыть смену').click()
    ]);
    assert.equal(mismatchResponse.status(), 409);
    const mismatch = await mismatchResponse.json();
    assert.equal(mismatch.code, 'closing_mismatch');
    assert.equal(String(mismatch.expected), String(balance));
    await see('Укажите причину расхождения');
    const openResponse = await fetch(`http://127.0.0.1:5081/api/shifts?cashboxId=${cashboxId}`, {headers: authorized});
    assert.equal(openResponse.status, 200);
    assert.ok((await openResponse.json()).some(shift => shift.status === 'open'));
    await page.getByLabel('Причина расхождения').fill(cents >= 50 ? 'Недостача 0,50' : 'Излишек 0,50');
    const [closedResponse] = await Promise.all([
      page.waitForResponse(response => response.url().endsWith('/close') && response.request().method() === 'POST'),
      button('Закрыть смену').click()
    ]);
    assert.equal(closedResponse.status(), 200);
    await see(cents >= 50 ? '-0,50' : '0,50');
    const [file] = await Promise.all([page.waitForEvent('download'), button('Скачать PDF').click()]);
    assert.equal(fs.readFileSync(await file.path()).subarray(0, 4).toString(), '%PDF');
  });
  await step('Журнал аудита показывает бизнес-события', async () => {
    await open('audit');
    for (const text of ['Закрыта смена', 'Отменена задолженность', 'Проведён межкассовый перевод', 'Проверено восстановление копии']) {
      await page.getByLabel('Действие', {exact: true}).or(page.locator('label', {hasText: 'Действие'}).locator('select')).first().selectOption({label: text});
      await page.locator('tbody strong', {hasText: text}).first().waitFor();
    }
  });
  await step('Страницы не выходят за экран на ПК, планшете и телефоне', async () => {
    const pages = ['overview', 'dashboard', 'operations', 'shifts', 'transfers', 'debts', 'reports', 'branches', 'representatives', 'cashboxes', 'counterparties', 'audit', 'users', 'backups', 'settings'];
    const wide = [];
    for (const [device, width, height] of [['desktop', 1440, 900], ['tablet', 768, 1024], ['phone', 390, 844], ['phone360', 360, 740], ['laptop', 1024, 768], ['wide', 1920, 1080]]) {
      await page.setViewportSize({width, height});
      for (const id of pages) {
        await page.evaluate(hash => {location.hash = hash;}, '#/' + id);
        await page.locator('#main-title').waitFor();
        await page.waitForTimeout(400);
        const extra = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
        if (extra > 1) wide.push(`${device} ${id}: +${extra}px ` + await page.evaluate(() => [...document.querySelectorAll('body *')].filter(x => x.getBoundingClientRect().right > innerWidth + 1).slice(0, 4).map(x => x.tagName + '.' + x.className + ' ' + x.textContent.slice(0, 40)).join(' ')));
        if (await page.locator('.error[role=alert]').count()) wide.push(`${device} ${id}: ошибка на странице`);
        if (process.argv.includes('--screenshots') && (device === 'desktop' ? ['dashboard', 'shifts', 'operations', 'reports', 'debts'] : ['dashboard']).includes(id)) {
          await page.waitForTimeout(1200);
          await page.screenshot({path: `docs/screenshots/${device}-${id}.png`});
        }
      }
    }
    assert.deepEqual(wide, []);
  });
  assert.deepEqual(problems, []);
  console.log('Рабочий день пройден в браузере.');
} catch (error) {
  console.error('FAIL ' + error.message);
  // В GitHub Actions причина видна в аннотациях без доступа к журналу.
  if (process.env.GITHUB_ACTIONS) console.log('::error title=e2e::' + (current + ': ' + error.message).slice(0, 1500).replaceAll('%', '%25').replaceAll('\n', '%0A'));
  await page.screenshot({path: '.runtime/e2e-failure.png'}).catch(() => {});
  process.exitCode = 1;
} finally {
  await browser.close();
  children.forEach(x => x.kill());
  fs.closeSync(log);
}
process.exit(process.exitCode || 0);
