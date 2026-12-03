import {tg} from './tg.js';

// Ключ перевода — русский текст. Язык читается один раз, поэтому его смена перезагружает страницу.
const browser = typeof window !== 'undefined';
export const language = browser && window.localStorage.getItem('faiza-language') === 'tg' ? 'tg' : 'ru';

export const translate = (text, lang) => lang === 'tg' && Object.hasOwn(tg, text) ? tg[text] : text;
export const t = text => translate(text, language);

export function switchLanguage() {
  window.localStorage.setItem('faiza-language', language === 'tg' ? 'ru' : 'tg');
  window.location.reload();
}

if (browser) document.documentElement.lang = language;
