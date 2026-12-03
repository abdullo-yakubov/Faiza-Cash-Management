import React from 'react';
import {api} from '../services/api.js';
import {money} from '../utils/format.js';
import {t} from '../i18n/index.js';

const statusLabels={never:t('ещё не запускалось'),running:t('выполняется'),success:t('успешно'),failed:t('ошибка'),available:t('Создана'),verified:t('Проверена'),unverified:t('Не подтверждена')};

export function BackupsPage({data,onRefresh,busy,setBusy,setNotice,setError}) {
  const [status,setStatus]=React.useState(null);
  const [statusError,setStatusError]=React.useState('');
  React.useEffect(()=>{const controller=new AbortController();api('/backups/status',{signal:controller.signal}).then(value=>{setStatus(value);setStatusError('');}).catch(error=>{if(!controller.signal.aborted)setStatusError(error.message);});return()=>controller.abort();},[data]);
  const run=async(action,message)=>{setBusy(true);setError('');try{const result=await action();setNotice(typeof message==='function'?message(result):message);onRefresh();}catch(e){setError(e.message);}finally{setBusy(false);}};
  return <section className="panel backups-panel">
    {statusError&&<div className="error" role="alert">{t('Не удалось загрузить статус резервного копирования:')} {statusError}</div>}
    {status&&<p className="field-hint">{t('Последняя попытка:')} {status.lastAttemptAt?new Date(status.lastAttemptAt).toLocaleString('ru-RU'):t('ещё не было')}{t('. Успех:')} {status.lastSuccessfulAt?new Date(status.lastSuccessfulAt).toLocaleString('ru-RU'):t('нет')}{t('. Статус:')} {statusLabels[status.status]||status.status}{t('. Интервал:')} {status.intervalHours} {t('ч. Хранение:')} {status.retentionDays} {t('дн.')}{status.error?` ${t('Ошибка:')} ${status.error}`:''}</p>}
    <div className="panel-heading"><div><h2>{t('Резервные копии PostgreSQL')}</h2><p>{t('Файлы хранятся на сервере. Клиентские пути не принимаются.')}</p></div><button className="button primary" disabled={busy} onClick={()=>run(()=>api('/backups',{method:'POST'}),t('Резервная копия создана.'))}>{t('Создать копию')}</button></div>
    <div className="table-scroll"><table><thead><tr><th>{t('Идентификатор')}</th><th>{t('Дата')}</th><th>{t('Размер')}</th><th>SHA-256</th><th>{t('Статус')}</th><th>{t('Проверка')}</th></tr></thead><tbody>{(data||[]).map(item=><tr key={item.id}><td><strong>{item.id}</strong></td><td>{new Date(item.createdAt).toLocaleString('ru-RU')}</td><td>{(item.sizeBytes/1024/1024).toFixed(2)} MB</td><td><code title={item.sha256}>{item.sha256?item.sha256.slice(0,12)+'…':'—'}</code></td><td><span className="badge posted">{statusLabels[item.status]||item.status}</span></td><td><button className="text-btn" disabled={busy} onClick={()=>run(()=>api('/backups/'+encodeURIComponent(item.id)+'/verify',{method:'POST'}),t('Целостность подтверждена.'))}>{t('Проверить')}</button> <button className="text-btn" disabled={busy} onClick={()=>run(()=>api('/backups/'+encodeURIComponent(item.id)+'/restore-test',{method:'POST'}),result=>`${t('Копия восстановлена в тестовой базе и проверена. Таблиц:')} ${result.tables}${t(', операций:')} ${result.operations}${t(', остаток:')} ${money(result.totalBalance)} TJS.`)}>{t('Проверить восстановление')}</button></td></tr>)}</tbody></table>{!data?.length&&<p className="muted">{t('Резервных копий пока нет.')}</p>}</div>
    <p className="field-hint">{t('Проверка восстановления разворачивает копию в отдельной тестовой базе, сверяет её и очищает базу. Рабочая база не изменяется. Если тестовая база не настроена, проверка недоступна.')}</p>
  </section>;
}
