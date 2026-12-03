import React, {useEffect, useState} from 'react';
import {CheckCircle, CircleX, Clock, ArrowDownLeft, ArrowUpRight, AlertTriangle, History} from 'lucide-react';
import {api} from '../services/api.js';
import {Dialog} from '../components/Dialog.jsx';
import {Loading} from '../components/PageParts.jsx';
import {Pager} from '../components/ui.jsx';
import {money, dateText, dateTimeText} from '../utils/format.js';
import {t} from '../i18n/index.js';

export const approvalStatus = {
  draft: [t('Черновик'), 'draft'], pending_approval: [t('На согласовании'), 'pending'], approved: [t('Согласован'), 'approved'],
  rejected: [t('Отклонён'), 'rejected'], posted: [t('Проведён'), 'posted']
};
const tabs = [['pending_approval', t('Ожидают решения')], ['approved', t('Согласованы')], ['rejected', t('Отклонены')], ['posted', t('Проведены')], ['all', t('Все')]];
const decisionLabels = {submitted: t('Отправлен на согласование'), approved: t('Согласован'), rejected: t('Отклонён')};

export function StatusBadge({status}) {
  const [label, style] = approvalStatus[status] || [status, 'draft'];
  return <span className={'badge status-' + style}>{label}</span>;
}

export function ApprovalsPage({route, onChange, boxes, currency, onDocument}) {
  const tab = route.tab || 'pending_approval';
  const [state, setState] = useState({status: 'loading'});
  const [selected, setSelected] = useState(null);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    setState({status: 'loading'});
    const params = new URLSearchParams({status: tab, page: route.index, pageSize: 15});
    api('/approvals?' + params, {signal: controller.signal}).then(data => setState({status: 'success', data}))
      .catch(error => { if (error.name !== 'AbortError') setState({status: error.status === 404 ? 'unsupported' : 'error', error}); });
    return () => controller.abort();
  }, [tab, route.index, revision]);
  const boxName = id => boxes.find(b => b.id === id)?.name || '№' + id;

  return <div className="v5-page approvals-page">
    <div className="fc-tabs" role="tablist" aria-label={t('Состояние документов')}>
      {tabs.map(([id, label]) => <button key={id} role="tab" aria-selected={tab === id} className={tab === id ? 'active' : ''} onClick={() => onChange({tab: id === 'pending_approval' ? '' : id, index: 1})}>{label}
        {id === 'pending_approval' && tab === id && state.status === 'success' && <span className="fc-tab-count">{state.data.total}</span>}</button>)}
    </div>
    {state.status === 'loading' ? <Loading/> : state.status === 'unsupported' ? <section className="panel page-state"><h2>{t('Согласования недоступны')}</h2><p>{t('Сервер пока не поддерживает двойной контроль документов.')}</p></section>
      : state.status === 'error' ? <section className="panel page-state" role="alert"><h2>{t('Не удалось загрузить данные')}</h2><p>{state.error.message}</p><button className="button primary" onClick={() => setRevision(r => r + 1)}>{t('Повторить загрузку')}</button></section>
      : <section className="panel">
        {!state.data.items.length ? <div className="empty"><CheckCircle size={28} aria-hidden="true"/><p>{tab === 'pending_approval' ? t('Документов, ожидающих решения, нет.') : t('Документы не найдены.')}</p></div> :
          <div className="table-scroll"><table><thead><tr><th>{t('Документ')}</th><th>{t('Касса')}</th><th>{t('Основание')}</th><th>{t('Автор')}</th><th>{t('Отправлен')}</th><th>{t('Состояние')}</th><th className="numeric">{t('Сумма')}, {currency}</th></tr></thead>
            <tbody>{state.data.items.map(({operation: o, canDecide, overdue}) => <tr key={o.id} className="clickable" onClick={() => setSelected({o, canDecide})}>
              <td><button className="document-btn" onClick={e => { e.stopPropagation(); setSelected({o, canDecide}); }}>{o.documentNumber || '№' + o.id}</button><small>{dateText(o.date)}</small></td>
              <td>{boxName(o.cashboxId)}</td>
              <td className="operation-description"><span className={'direction ' + o.type}>{o.type === 'income' ? <ArrowDownLeft size={14} aria-hidden="true"/> : <ArrowUpRight size={14} aria-hidden="true"/>}{o.type === 'income' ? t('Приход') : t('Расход')}</span>{o.description}{o.category && <small>{o.category}</small>}</td>
              <td>{o.createdBy || '—'}</td>
              <td>{dateTimeText(o.submittedAt)}{overdue && <small className="overdue"><AlertTriangle size={13} aria-hidden="true"/>{t('Ждёт больше суток')}</small>}</td>
              <td><StatusBadge status={o.status}/>{canDecide && <small className="can-decide">{t('Требует вашего решения')}</small>}</td>
              <td className={'numeric amount ' + o.type}>{o.type === 'income' ? '+' : '−'} {money(o.amount)}</td>
            </tr>)}</tbody></table></div>}
        <Pager index={route.index} total={state.data.total} onChange={index => onChange({index})}/>
      </section>}
    {selected && <ApprovalDialog item={selected} currency={currency} boxName={boxName} onClose={() => setSelected(null)} onOpenDocument={onDocument}
      onDone={() => { setSelected(null); setRevision(r => r + 1); }}/>}
  </div>;
}

function ApprovalDialog({item: {o, canDecide}, currency, boxName, onClose, onDone, onOpenDocument}) {
  const [history, setHistory] = useState(null), [mode, setMode] = useState('view'), [error, setError] = useState(''), [busy, setBusy] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    api('/operations/' + o.id + '/history', {signal: controller.signal}).then(setHistory).catch(e => { if (e.name !== 'AbortError') setHistory({error: e.message}); });
    return () => controller.abort();
  }, [o.id]);
  const decide = async event => {
    event.preventDefault();
    if (busy) return;
    const reason = String(new FormData(event.currentTarget).get('reason') || '').trim();
    if (mode === 'reject' && !reason) { setError(t('Укажите причину отклонения.')); return; }
    setBusy(true); setError('');
    try { await api('/operations/' + o.id + '/' + (mode === 'reject' ? 'reject' : 'approve'), {method: 'POST', body: {expectedVersion: o.version, reason: reason || null}}); onDone(); }
    catch (failure) { setError(failure.message); } finally { setBusy(false); }
  };
  const footer = mode === 'view' ? <>
    {canDecide && <button className="button danger" onClick={() => setMode('reject')}><CircleX size={17} aria-hidden="true"/>{t('Отклонить')}</button>}
    {canDecide && <button className="button primary" onClick={() => setMode('approve')}><CheckCircle size={17} aria-hidden="true"/>{t('Согласовать')}</button>}
    {!canDecide && <button className="button secondary" onClick={onClose}>{t('Закрыть')}</button>}
  </> : <>
    <button className="button secondary" disabled={busy} onClick={() => { setMode('view'); setError(''); }}>{t('Назад')}</button>
    <button className={'button ' + (mode === 'reject' ? 'danger' : 'primary')} form="decision-form" disabled={busy}>{busy ? t('Сохранение…') : mode === 'reject' ? t('Подтвердить отклонение') : t('Подтвердить согласование')}</button>
  </>;
  return <Dialog title={o.documentNumber || t('Документ') + ' №' + o.id} onClose={onClose} busy={busy} footer={footer}>
    <div className="document-detail">
      <StatusBadge status={o.status}/>
      <p className={'detail-amount ' + o.type}>{o.type === 'income' ? '+' : '−'} {money(o.amount)} <small>{currency}</small></p>
      <dl>
        <dt>{t('Касса')}</dt><dd>{boxName(o.cashboxId)}</dd>
        <dt>{t('Дата документа')}</dt><dd>{dateText(o.date)}</dd>
        <dt>{t('Основание')}</dt><dd>{o.description || '—'}</dd>
        <dt>{t('Категория')}</dt><dd>{o.category || '—'}</dd>
        <dt>{t('Контрагент')}</dt><dd>{o.counterparty || '—'}</dd>
        <dt>{t('Автор')}</dt><dd>{o.createdBy || '—'}</dd>
        <dt>{t('Создан')}</dt><dd>{dateTimeText(o.createdAt)}</dd>
        {o.rejectionReason && <><dt>{t('Причина отклонения')}</dt><dd>{o.rejectionReason}</dd></>}
      </dl>
      {!canDecide && o.status === 'pending_approval' && <p className="form-hint">{t('Решение принимает другой сотрудник: собственный документ согласовать нельзя.')}</p>}
      {o.status === 'approved' && <p className="form-hint">{t('Документ согласован, но остаток изменится только после проведения.')}</p>}
      {mode !== 'view' && <form id="decision-form" onSubmit={decide} className="decision-form">
        <label className="field"><span>{mode === 'reject' ? t('Причина отклонения *') : t('Комментарий (необязательно)')}</span>
          <textarea name="reason" maxLength={500} required={mode === 'reject'} autoFocus/></label>
      </form>}
      {error && <p className="error" role="alert">{error}</p>}
      <h3><History size={17} aria-hidden="true"/> {t('История согласования')}</h3>
      {!history ? <Loading/> : history.error ? <p className="error">{history.error}</p> : !history.decisions?.length ? <p className="muted">{t('Решений ещё не было.')}</p> :
        <ol className="sec-timeline">{history.decisions.map(d => <li key={d.id} className={d.action === 'rejected' ? 'alarm' : ''}><time>{dateTimeText(d.timestampUtc)}</time>
          <strong>{decisionLabels[d.action] || d.action}</strong><span>{[d.actor, d.reason].filter(Boolean).join(' · ')}</span></li>)}</ol>}
      {onOpenDocument && <button className="text-btn" onClick={() => { onClose(); onOpenDocument(o); }}><Clock size={15} aria-hidden="true"/>{t('Открыть карточку документа')}</button>}
    </div>
  </Dialog>;
}
