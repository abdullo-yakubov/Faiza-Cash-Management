import {sessionUser} from './contracts.js';
import {t,language} from '../i18n/index.js';
let accessToken = null;
let refreshing;
export const setToken = value => { accessToken = value; };
async function refresh() {
  refreshing ??= fetch('/api/auth/refresh', {method:'POST',credentials:'include',headers:{'X-Faiza-Request':'1'}}).then(async r=>{if(!r.ok) {setToken(null); throw new ApiError(t('Сеанс завершён. Войдите в систему повторно.'),401);} const data=await r.json(); const user=sessionUser(data); accessToken=data.accessToken; return user;}).finally(()=>{refreshing=null;});
  return refreshing;
}
export const restoreSession=refresh;
export class ApiError extends Error { constructor(message,status=0,errors={},code='') {super(message);this.code=code;this.name='ApiError';this.status=status;this.errors=errors;} }
export async function api(path,{method='GET',body,raw=false,retry=true,signal}={}) {
  let r;
  try {r=await fetch('/api'+path,{method,signal,credentials:'include',headers:{'X-Faiza-Request':'1','X-Faiza-Language':language,...(body?{'Content-Type':'application/json'}:{}),...(accessToken?{Authorization:`Bearer ${accessToken}`}:{})},body:body?JSON.stringify(body):undefined});}
  catch(error){if(error.name==='AbortError')throw error;throw new ApiError(t('Сервер недоступен. Проверьте соединение и повторите попытку.'));}
  if(r.status===401 && retry && !path.startsWith('/auth/')) { await refresh(); return api(path,{method,body,raw,retry:false,signal}); }
  if(!r.ok) { const p=await r.json().catch(()=>({})); throw new ApiError((p.detail && t(p.detail)) || ({400:t('Проверьте введённые данные.'),401:t('Сеанс завершён. Войдите повторно.'),403:t('Недостаточно прав для этого действия.'),404:t('Запись не найдена.'),409:t('Данные уже изменены. Обновите страницу.'),429:t('Слишком много запросов. Повторите позже.')}[r.status]) || t('Не удалось выполнить запрос. Повторите попытку.'),r.status,p.errors,p.code); }
  return raw ? r.blob() : r.status===204 ? null : r.json();
}
export async function download(path,name) { const blob=await api(path,{raw:true}); const url=URL.createObjectURL(blob); const a=document.createElement('a');a.href=url;a.download=name;a.click();setTimeout(()=>URL.revokeObjectURL(url),1000); }
