import React from 'react';
import {t} from '../i18n/index.js';
export function PageState({state,onRetry,onLogin,children}) {
  if(state.status==='loading')return <section className="panel page-state" role="status" aria-live="polite"><span className="loader"/><h2>{t('Загрузка данных…')}</h2><p>{t('Финансовые показатели появятся после ответа сервера.')}</p></section>;
  if(state.status==='error'){const code=state.error?.status;return <section className="panel page-state" role="alert"><h2>{code===403?t('Недостаточно прав'):code===401?t('Сеанс завершён'):t('Не удалось загрузить данные')}</h2><p>{state.error.message}</p><button className="button primary" onClick={code===401?onLogin:onRetry}>{code===401?t('Войти повторно'):t('Повторить загрузку')}</button></section>;}
  return children;
}
