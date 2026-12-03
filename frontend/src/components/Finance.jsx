import React, {useEffect, useState} from 'react';
import {api, download} from '../services/api.js';
import {dateText, money, monthStart, today} from '../utils/format.js';
import {Field} from './ui.jsx';
import {Dialog} from './Dialog.jsx';
import {t} from '../i18n/index.js';

// Выгрузка CSV и PDF: сервер использует те же фильтры, что и страница.
export function ExportButtons({path, name, query = '', onError}) {
  const [busy, setBusy] = useState(false);
  async function save(format) {
    setBusy(true);
    try {await download(`/reports/${path}.${format}?${query}`, `${name}.${format}`);}
    catch (failure) {onError?.(failure.message);}
    finally {setBusy(false);}
  }
  return <div className="row-actions">
    <button type="button" className="button secondary" disabled={busy} onClick={() => save('csv')}>{t('Скачать CSV')}</button>
    <button type="button" className="button secondary" disabled={busy} onClick={() => save('pdf')}>{t('Скачать PDF')}</button>
  </div>;
}

export function usePeriod() {
  const [period, setPeriod] = useState(() => ({from: monthStart(), to: today()}));
  const set = name => event => event.target.value && setPeriod(current => ({...current, [name]: event.target.value}));
  const inputs = <>
    <label>{t('Начало периода')}<input type="date" value={period.from} max={period.to} onChange={set('from')}/></label>
    <label>{t('Конец периода')}<input type="date" value={period.to} min={period.from} max={today()} onChange={set('to')}/></label>
  </>;
  return [period, inputs];
}

// Отмена всегда требует причину, она сохраняется в журнале.
export function CancelDialog({title, busy, error, onClose, onSubmit}) {
  const [reason, setReason] = useState('');
  return <Dialog title={title} busy={busy} onClose={onClose}
    footer={<><button type="button" className="button secondary" disabled={busy} onClick={onClose}>{t('Не отменять')}</button><button form="cancel-form" className="button primary" disabled={busy}>{t('Подтвердить отмену')}</button></>}>
    <form id="cancel-form" onSubmit={event => {event.preventDefault(); onSubmit(reason);}}>
      {error && <p className="error" role="alert">{error}</p>}
      <Field label={t('Причина отмены')}><textarea required minLength={3} maxLength={500} value={reason} onChange={event => setReason(event.target.value)}/></Field>
    </form>
  </Dialog>;
}

export function OpeningBalance({box, currency, canEdit, onSaved}) {
  const [data, setData] = useState(null);
  const [form, setForm] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    api(`/cashboxes/${box.id}/opening`, {signal: controller.signal}).then(setData).catch(failure => {if (failure.name !== 'AbortError') setError(failure.message);});
    return () => controller.abort();
  }, [box.id]);
  async function save(event) {
    event.preventDefault();
    setBusy(true);
    setError('');
    try {
      setData(await api(`/cashboxes/${box.id}/opening`, {method: 'PUT', body: form}));
      setForm(null);
      onSaved?.();
    } catch (failure) {setError(failure.message);}
    finally {setBusy(false);}
  }
  if (!data) return error ? <p className="error" role="alert">{error}</p> : null;
  return <div className="opening-balance">
    <p className="field-hint">{data.date ? <>{t('Начальный остаток:')} {money(data.amount)} {currency} {t('на')} {dateText(data.date)}</> : t('Начальный остаток не задан.')}</p>
    {canEdit && box.active && !data.locked && <button type="button" className="text-btn" onClick={() => {setError(''); setForm({date: data.date || today(), amount: data.amount || ''});}}>{t('Задать начальный остаток')}</button>}
    {form && <Dialog title={t('Начальный остаток кассы')} busy={busy} onClose={() => setForm(null)}
      footer={<><button type="button" className="button secondary" disabled={busy} onClick={() => setForm(null)}>{t('Отмена')}</button><button form="opening-form" className="button primary" disabled={busy}>{t('Сохранить')}</button></>}>
      <form id="opening-form" onSubmit={save}>
        {error && <p className="error" role="alert">{error}</p>}
        <p className="field-hint">{t('Сумма вводится один раз. После сохранения изменить её нельзя.')}</p>
        <Field label={t('Дата начала учёта')}><input required type="date" max={today()} value={form.date} onChange={event => setForm({...form, date: event.target.value})}/></Field>
        <label className="field"><span>{t('Сумма,')} {currency}</span><input required type="number" min="0" step="0.01" value={form.amount} onChange={event => setForm({...form, amount: event.target.value})}/></label>
      </form>
    </Dialog>}
  </div>;
}
