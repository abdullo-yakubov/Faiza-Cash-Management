// V10.1.1: страница входа помещается в окно без прокрутки на стандартных desktop-разрешениях,
// без горизонтальной прокрутки на всех размерах (360–1920). Серверы не запускает: укажите работающий Vite/preview.
//   node tests/e2e/login-fit.mjs --web=http://127.0.0.1:5197 [--screenshots=docs/v10.1.1/screenshots/login]
import fs from 'node:fs';
import path from 'node:path';
import {chromium} from 'playwright-core';

const arg = name => process.argv.find(x => x.startsWith('--' + name + '='))?.split('=').slice(1).join('=');
const web = arg('web') || 'http://127.0.0.1:5197';
const shots = arg('screenshots');
if (shots) fs.mkdirSync(shots, {recursive: true});
// [ширина, высота, требуется ли отсутствие вертикальной прокрутки]
const sizes = [[1920, 1080, true], [1600, 900, true], [1536, 864, true], [1440, 900, true], [1366, 768, true], [1280, 720, true],
  [1024, 768, true], [768, 1024, false], [390, 844, false], [360, 800, false]];
const executable = [process.env.CHROME_PATH, 'C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Google/Chrome/Application/chrome.exe', '/usr/bin/google-chrome']
  .filter(Boolean).find(file => fs.existsSync(file));
const browser = await chromium.launch({executablePath: executable, headless: true});
const results = [];
try {
  for (const theme of ['light', 'dark']) {
    const context = await browser.newContext();
    await context.addInitScript(value => localStorage.setItem('faiza-theme', value), theme);
    const page = await context.newPage();
    for (const [width, height, fit] of sizes) {
      await page.setViewportSize({width, height});
      await page.goto(web + '/', {waitUntil: 'networkidle'});
      await page.waitForSelector('.login-box');
      await page.waitForTimeout(900); // анимация появления
      const m = await page.evaluate(() => ({sw: document.documentElement.scrollWidth, sh: document.documentElement.scrollHeight,
        iw: innerWidth, ih: innerHeight, button: document.querySelector('.login-box button.primary')?.getBoundingClientRect().bottom ?? null}));
      const problems = [];
      if (m.sw > m.iw) problems.push(`horizontal scroll ${m.sw}>${m.iw}`);
      if (fit && m.sh > m.ih) problems.push(`vertical scroll ${m.sh}>${m.ih}`);
      if (fit && (m.button === null || m.button > m.ih)) problems.push('login button below the fold');
      results.push({theme, width, height, ...m, ok: problems.length === 0, problems});
      console.log(`${problems.length ? 'FAIL' : 'PASS'} ${theme} ${width}x${height} scroll ${m.sw}x${m.sh}${problems.length ? ' — ' + problems.join('; ') : ''}`);
      if (shots && theme === 'light' && [1920, 1366, 390].includes(width)) await page.screenshot({path: path.join(shots, `login-${width}x${height}.png`)});
    }
    await context.close();
  }
} finally { await browser.close(); }
fs.mkdirSync('.runtime', {recursive: true});
fs.writeFileSync('.runtime/login-fit.json', JSON.stringify(results, null, 2));
const failed = results.filter(r => !r.ok).length;
console.log(`login-fit: ${results.length - failed}/${results.length} passed`);
process.exit(failed ? 1 : 0);
