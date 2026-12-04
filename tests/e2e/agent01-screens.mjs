// Agent 01: снимки реального интерфейса на локальном API (не макеты).
// Запуск: node tests/e2e/agent01-screens.mjs --out=docs/v10/agent-01/screenshots/after [--web=http://127.0.0.1:5293] [--pages=a,b] [--quick]
// Вход выполняется администратором из .runtime/local.json; браузерные ошибки и горизонтальная прокрутка пишутся в report.json.
import fs from 'node:fs';
import path from 'node:path';
import {createRequire} from 'node:module';
const require = createRequire(import.meta.url);
const {chromium} = require('./node_modules/playwright-core');

const arg = name => process.argv.find(a => a.startsWith('--' + name + '='))?.split('=').slice(1).join('=');
const web = arg('web') || 'http://127.0.0.1:5293';
const out = path.resolve(arg('out') || 'docs/v10/agent-01/screenshots/after');
const quick = process.argv.includes('--quick');
const local = JSON.parse(fs.readFileSync('.runtime/local.json', 'utf8'));
const widths = quick ? [390, 1440] : [360, 390, 768, 1024, 1440, 1920];
const allPages = (arg('pages') || 'overview,dashboard,operations,company').split(',');
fs.mkdirSync(out, {recursive: true});

const browser = await chromium.launch(process.env.CHROMIUM_PATH ? {executablePath: process.env.CHROMIUM_PATH} : {channel: 'chrome'});
const report = [];
try {
  for (const theme of ['light', 'dark']) {
    for (const language of ['ru', 'tg']) {
      if (language === 'tg' && theme === 'dark') continue;
      const context = await browser.newContext({viewport: {width: 1440, height: 900}, colorScheme: theme, locale: 'ru-RU'});
      await context.addInitScript(([th, lang]) => { localStorage.setItem('faiza-theme', th); localStorage.setItem('faiza-language', lang); }, [theme, language]);
      const page = await context.newPage();
      const errors = [];
      page.on('console', m => { if (m.type() === 'error') errors.push(m.text().slice(0, 300)); });
      page.on('pageerror', e => errors.push('pageerror: ' + e.message.slice(0, 300)));
      // Экран входа — до авторизации.
      for (const width of widths) {
        await page.setViewportSize({width, height: width < 800 ? 820 : 900});
        await page.goto(web + '/', {waitUntil: 'networkidle'});
        await page.waitForSelector('[name=login]');
        await page.screenshot({path: path.join(out, `login-${theme}-${language}-${width}.png`)});
        if (width !== widths[widths.length - 1] && (quick || theme !== 'light' || language !== 'ru')) continue;
      }
      await page.setViewportSize({width: 1440, height: 900});
      await page.locator('[name=login]').fill(local.Seed__AdminLogin);
      await page.locator('[name=password]').fill(local.Seed__AdminPassword);
      await page.locator('form button[type=submit], form button:not([type])').first().click();
      try { await page.waitForSelector('#main-title', {timeout: 20000}); }
      catch (error) { await page.screenshot({path: path.join(out, `login-failed-${theme}-${language}.png`)}); throw error; }
      const pages = language === 'tg' || theme === 'dark' ? allPages.slice(0, 3) : allPages;
      for (const name of pages) {
        for (const width of widths) {
          await page.setViewportSize({width, height: width < 800 ? 820 : 900});
          await page.goto(web + '/#/' + name, {waitUntil: 'networkidle'});
          await page.waitForSelector('#main-title', {timeout: 20000});
          await page.waitForFunction(() => !document.querySelector('.v5-skeleton, .fz-skeleton, .page-state .loader'), null, {timeout: 20000}).catch(() => {});
          await page.waitForTimeout(500);
          const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
          const file = `${name}-${theme}-${language}-${width}.png`;
          await page.screenshot({path: path.join(out, file), fullPage: width >= 1024});
          report.push({file, page: name, theme, language, width, horizontalOverflowPx: overflow});
        }
      }
      report.push({theme, language, consoleErrors: [...new Set(errors)]});
      await context.close();
    }
  }
} finally {
  await browser.close();
  fs.writeFileSync(path.join(out, 'report.json'), JSON.stringify(report, null, 2));
}
const bad = report.filter(r => r.horizontalOverflowPx > 0);
console.log(`screens: ${report.filter(r => r.file).length}, overflow: ${bad.map(r => r.file).join(', ') || 'none'}`);
console.log('console errors:', JSON.stringify(report.filter(r => r.consoleErrors).map(r => [r.theme, r.language, r.consoleErrors.length])));
