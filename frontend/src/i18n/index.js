
// Ключ перевода — русский текст. Язык читается один раз при загрузке, поэтому смена языка перезагружает
// страницу: так на экране не остаются строки, вычисленные на прежнем языке.
const browser = typeof window !== 'undefined';
export const languages = [
  {code: 'ru', label: 'Русский', short: 'RU', locale: 'ru-RU'},
  {code: 'tg', label: 'Тоҷикӣ', short: 'TJ', locale: 'tg-TJ'},
  {code: 'en', label: 'English', short: 'EN', locale: 'en-GB'}
];
const stored = browser ? window.localStorage.getItem('faiza-language') : null;
export const language = languages.some(item => item.code === stored) ? stored : 'ru';
// Загружается только словарь выбранного языка: русский интерфейс не скачивает переводы.
const loaders = {tg: () => import('./tg.js').then(m => m.tg), en: () => import('./en.js').then(m => m.en)};
const dictionaries = {};
if (language !== 'ru') dictionaries[language] = await loaders[language]();
// Для тестов и инструментов: словари других языков подгружаются по запросу.
export async function loadDictionary(lang) { if (!dictionaries[lang] && loaders[lang]) dictionaries[lang] = await loaders[lang](); return dictionaries[lang]; }
export const locale = languages.find(item => item.code === language).locale;

export const translate = (text, lang) => {
  const dictionary = dictionaries[lang];
  return dictionary && Object.hasOwn(dictionary, text) ? dictionary[text] : text;
};
export const t = text => translate(text, language);

export function switchLanguage(next) {
  const code = typeof next === 'string' ? next : language === 'tg' ? 'ru' : 'tg';
  if (!languages.some(item => item.code === code) || code === language) return;
  window.localStorage.setItem('faiza-language', code);
  window.location.reload();
}

if (browser) document.documentElement.lang = language;
