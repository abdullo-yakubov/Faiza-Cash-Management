// Готовит локальные ресурсы логотипа FAIZA Distribution Company из оригинальных SVG компании (V10, A01.4).
// Геометрия и пропорции не меняются: файлы только очищаются от пробелов, а для тёмного фона синие
// элементы заменяются белым, как в официальном белом варианте логотипа.
// Запуск: node scripts/brand-assets.mjs <папка с FAIZABRAND-24.svg (горизонтальный) и FAIZABRAND-72.svg (вертикальный белый)>
import fs from 'node:fs';
import path from 'node:path';
const source = process.argv[2];
if (!source) { console.error('Укажите папку с оригинальными SVG.'); process.exit(1); }
const out = 'frontend/public/brand';
const read = name => fs.readFileSync(path.join(source, name), 'utf8');
const clean = svg => svg.replace(/<\?xml[^>]*>/, '').replace(/\s+id="Layer_1"|\s+data-name="[^"]*"/g, '').replace(/>\s+</g, '><').replace(/\s{2,}/g, ' ').trim();
const horizontal = clean(read('FAIZABRAND-24.svg'));
const stacked = clean(read('FAIZABRAND-72.svg'));
if (/<script|on\w+=|href=/i.test(horizontal + stacked)) throw new Error('SVG содержит скрипт или ссылку.');
const title = text => svg => svg.replace(/<svg([^>]*)>/, `<svg$1 role="img" aria-label="${text}"><title>${text}</title>`);
const name = title('FAIZA Distribution Company');
const onDark = svg => svg.replace('.cls-1{fill:#4e61bd;}', '.cls-1{fill:#fff;}').replace('.cls-2{fill:#4e61b7;}', '.cls-2{fill:#fff;}');
// Эмблема: фигуры 6–16 горизонтального файла (орёл, гора, звёзды) в собственных границах 270×207.
const paths = [...horizontal.matchAll(/<path[^>]*\/?>(?:<\/path>)?/g)].map(m => m[0]);
const style = horizontal.match(/<defs>.*<\/defs>/)[0];
const emblem = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 270 207">${style}${paths.slice(5, 16).join('')}</svg>`;
const files = {
  'faiza-logo.svg': name(horizontal),
  'faiza-logo-on-dark.svg': name(onDark(horizontal)),
  'faiza-logo-stacked-white.svg': name(stacked),
  'faiza-emblem.svg': title('FAIZA')(emblem),
  'faiza-emblem-on-dark.svg': title('FAIZA')(onDark(emblem))
};
for (const [file, svg] of Object.entries(files)) fs.writeFileSync(path.join(out, file), svg + '\n');
// Значок вкладки: эмблема по центру белого квадрата, читается на светлых и тёмных вкладках.
const inner = emblem.replace(/^<svg[^>]*>/, '').replace(/<\/svg>$/, '');
fs.writeFileSync('frontend/public/favicon.svg', `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 300"><rect width="300" height="300" rx="66" fill="#fff"/><g transform="translate(19 46.5)">${inner}</g></svg>\n`);
for (const file of [...Object.keys(files).map(f => path.join(out, f)), 'frontend/public/favicon.svg']) console.log(file, fs.statSync(file).size, 'B');
