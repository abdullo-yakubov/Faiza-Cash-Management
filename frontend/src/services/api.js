import {sessionUser} from './contracts.js';
import {t,language} from '../i18n/index.js';
let accessToken = null;
let refreshing;
// Разница между часами сервера и компьютера. Часы в шапке и «сегодня» не зависят от неверно настроенного ПК.
let clockOffset = 0;
export const serverNow = () => Date.now() + clockOffset;
export function syncClock(serverUtc, sentAt, receivedAt) {
  const server = Date.parse(serverUtc);
  if (!Number.isNaN(server)) clockOffset = server - (sentAt + receivedAt) / 2;
}
export const setToken = value => { accessToken = value; };
// Событие для оболочки: сервер ответил 423 «рабочее место заблокировано».
export const sessionEvents = typeof window !== 'undefined' ? new EventTarget() : null;
async function refresh() {
  refreshing ??= fetch('/api/auth/refresh', {method:'POST',credentials:'include',headers:{'X-Faiza-Request':'1'}}).then(async r=>{if(!r.ok) {setToken(null); throw new ApiError(t('Сеанс завершён. Войдите в систему повторно.'),401);} const data=await r.json(); const user=sessionUser(data); accessToken=data.accessToken; return user;}).finally(()=>{refreshing=null;});
  return refreshing;
}
export const restoreSession=refresh;
export class ApiError extends Error { constructor(message,status=0,errors={},code='') {super(message);this.code=code;this.name='ApiError';this.status=status;this.errors=errors;} }
const fallback = status => ({400:t('Проверьте введённые данные.'),401:t('Сеанс завершён. Войдите повторно.'),403:t('Недостаточно прав для этого действия.'),404:t('Запись не найдена.'),409:t('Данные уже изменены. Обновите страницу.'),423:t('Рабочее место заблокировано. Подтвердите личность, чтобы продолжить.'),429:t('Слишком много запросов. Повторите позже.')}[status]);
// background: запрос не считается действием сотрудника и не продлевает время до автоблокировки.
export async function api(path,{method='GET',body,raw=false,retry=true,signal,background=false}={}) {
  let r;
  try {r=await fetch('/api'+path,{method,signal,credentials:'include',headers:{'X-Faiza-Request':'1','X-Faiza-Language':language,...(background?{'X-Faiza-Background':'1'}:{}),...(body?{'Content-Type':'application/json'}:{}),...(accessToken?{Authorization:`Bearer ${accessToken}`}:{})},body:body?JSON.stringify(body):undefined});}
  catch(error){if(error.name==='AbortError')throw error;throw new ApiError(t('Сервер недоступен. Проверьте соединение и повторите попытку.'),0,{},'network');}
  if(r.status===401 && retry && !path.startsWith('/auth/')) { await refresh(); return api(path,{method,body,raw,retry:false,signal,background}); }
  if(!r.ok) {
    const p=await r.json().catch(()=>({}));
    const error=new ApiError((p.detail && t(p.detail)) || fallback(r.status) || t('Не удалось выполнить запрос. Повторите попытку.'),r.status,p.errors,p.code);
    if(r.status===423) sessionEvents?.dispatchEvent(new Event('locked'));
    if(p.code==='session_revoked') sessionEvents?.dispatchEvent(new Event('revoked'));
    throw error;
  }
  return raw ? r.blob() : r.status===204 ? null : r.json();
}
export async function download(path,name) { const blob=await api(path,{raw:true}); const url=URL.createObjectURL(blob); const a=document.createElement('a');a.href=url;a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(url),1000); }
// Двоичное тело (фото профиля). Ответ и ошибки разбираются так же, как в api().
export async function uploadBinary(path,blob,{retry=true}={}) {
  let r;
  try {r=await fetch('/api'+path,{method:'PUT',credentials:'include',headers:{'X-Faiza-Request':'1','X-Faiza-Language':language,'Content-Type':blob.type||'application/octet-stream',...(accessToken?{Authorization:'Bearer '+accessToken}:{})},body:blob});}
  catch{throw new ApiError(t('Сервер недоступен. Проверьте соединение и повторите попытку.'),0,{},'network');}
  if(r.status===401&&retry){await refresh();return uploadBinary(path,blob,{retry:false});}
  if(!r.ok){const p=await r.json().catch(()=>({}));throw new ApiError((p.detail&&t(p.detail))||fallback(r.status)||t('Не удалось выполнить запрос. Повторите попытку.'),r.status,p.errors,p.code);}
  return r.status===204?null:r.json();
}
