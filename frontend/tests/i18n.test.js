import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import {tg} from '../src/i18n/tg.js';
import {t, translate, loadDictionary} from '../src/i18n/index.js';
await loadDictionary('tg');
await loadDictionary('en');

const sources = fs.readdirSync('src', {recursive: true}).map(String).filter(x => /\.jsx?$/.test(x) && !x.startsWith('i18n')).map(x => fs.readFileSync('src/' + x, 'utf8'));

test('every wrapped interface string has a Tajik translation', () => {
  const keys = new Set(sources.flatMap(code => [...code.matchAll(/\bt\('((?:[^'\\]|\\.)*)'\)/g)].map(match => match[1])));
  assert.ok(keys.size > 500);
  assert.deepEqual([...keys].filter(key => !tg[key]), []);
});

test('every interface string has an English translation and Tajik text uses Tajik letters', async () => {
  const {en} = await import('../src/i18n/en.js');
  const keys = new Set(sources.flatMap(code => [...code.matchAll(/\bt\('((?:[^'\\]|\\.)*)'\)/g)].map(match => match[1])));
  assert.deepEqual([...keys].filter(key => !en[key]), []);
  assert.deepEqual(Object.entries(en).filter(([, value]) => /[А-Яа-яЁё]/.test(value)).map(([key]) => key), []);
  assert.match(Object.values(tg).join(' '), /[ғӣқӯҳҷ]/);
  assert.equal(translate('Безопасность', 'en'), 'Security');
});

test('Russian stays the default and unknown text is returned unchanged', () => {
  assert.equal(t('Касса'), 'Касса');
  assert.equal(translate('Сотрудник', 'tg'), 'Корманд');
  assert.equal(translate('Произвольное название', 'tg'), 'Произвольное название');
  assert.equal(translate('constructor', 'tg'), 'constructor');
});

test('interface code has no unwrapped Russian text', () => {
  const left = sources.flatMap(code => code.replace(/\bt\('(?:[^'\\]|\\.)*'\)/g, '').replace(/^\s*\/\/.*$/gm, '').replace("'Русский':'Тоҷикӣ'", '').match(/[А-Яа-яЁё]+/g) || []);
  assert.deepEqual(left, []);
});
