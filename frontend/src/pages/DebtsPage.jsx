import React, {useCallback, useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {dateText, money, today} from '../utils/format.js';
import {Loading, Select, basisLabels} from '../components/PageParts.jsx';
import {CancelDialog, ExportButtons} from '../components/Finance.jsx';
import {Pager} from '../components/ui.jsx';
import {Check} from '../components/icons.jsx';
import {t} from '../i18n/index.js';

const directions = [['receivable', t('К получению')], ['payable', t('К оплате')]];
const statuses = [['open', t('Открыта')], ['partially_paid', t('Частично оплачена')], ['paid', t('Оплачена')], ['cancelled', t('Отменена')]];
const labelOf = (options, id) => options.find(x => x[0] === id)?.[1] || id;

// Платёж выбирается из проведённых документов контрагента, вводить номер вручную не нужно.
function PaymentForm({debt, boxes, currency, busy, onSubmit, onCancel}) {
  const [payments, setPayments] = useState(null);
  const [operationId, setOperationId] = useState('');
  const [amount, setAmount] = useState('');
  const [error, setError] = useState('');
  const boxIds = boxes.map(x => x.id).join(',');
  useEffect(() => {
    const controller = new AbortController();
    Promise.all(boxIds.split(',').filter(Boolean).map(id => api('/operations?' + new URLSearchParams({
      cashboxId: id, counterpartyId: debt.counterpartyId, status: 'posted', type: debt.direction === 'receivable' ? 'income' : 'expense', pageSize: 100
    }), {signal: controller.signal})))
      .then(pages => setPayments(pages.flatMap(x => x.items).filter(x => !x.isReversal && !x.reversalId)))
      .catch(failure => {if (failure.name !== 'AbortError') {setError(failure.message); setPayments([]);}});
    return () => controller.abort();
  }, [boxIds, debt.counterpartyId, debt.direction]);
  if (!payments) return <Loading/>;
  return <form className="v5-form" onSubmit={e => {e.preventDefault(); onSubmit({operationId: Number(operationId), amount});}}>
    {error && <p className="error" role="alert">{error}</p>}
    {!payments.length && <p className="muted">{t('У контрагента нет подходящих проведённых документов. Сначала проведите')} {debt.direction === 'receivable' ? t('приход') : t('расход')}.</p>}
    <Select label={t('Проведённый документ')} value={operationId} onChange={setOperationId} options={payments.map(x => [x.id, `${x.documentNumber} · ${dateText(x.date)} · ${money(x.amount)} ${currency}`])}/>
    <label className="field"><span>{t('Сумма погашения,')} {currency}</span><input required type="number" min="0.01" max={debt.remaining} step="0.01" value={amount} onChange={e => setAmount(e.target.value)}/></label>
    <div className="modal-actions"><button type="button" className="button secondary" onClick={onCancel}>{t('Отмена')}</button><button className="button primary" disabled={busy || !operationId}>{t('Погасить долг')}</button></div>
  </form>;
}

export function DebtsPage({parties, boxes, users = [], currency = 'TJS', canWrite, canCancel}) {
  const [rows, setRows] = useState(null);
  const [summary, setSummary] = useState(null);
  const [selectedId, setSelectedId] = useState(null);
  const [history, setHistory] = useState(null);
  const [mode, setMode] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');
  const [filters, setFilters] = useState({q: '', direction: '', status: '', responsibleId: '', overdueOnly: false});
  const [form, setForm] = useState(() => ({counterpartyId: '', direction: 'receivable', basisType: 'order', basisReference: '', totalAmount: '', dueDate: today(), branchId: '', responsibleId: '', requestKey: crypto.randomUUID()}));
  const [page, setPage] = useState({index: 1, total: 0});
  const branches = [...new Map(boxes.filter(x => x.branchId).map(x => [x.branchId, x.branch])).entries()];
  const reportQuery = new URLSearchParams(Object.entries({...filters, q: filters.q.trim()}).filter(([, value]) => value)).toString();
  const filter = name => value => {setPage(current => ({...current, index: 1})); setFilters(current => ({...current, [name]: value}));};
  const set = name => value => setForm(current => ({...current, [name]: value}));
  const selected = rows?.find(x => x.id === selectedId);

  const load = useCallback(async signal => {
    try {
      const report = await api(`/reports/settlements?${reportQuery}&page=${page.index}&pageSize=15`, {signal});
      setRows(report.items);
      setPage(current => ({...current, total: report.total}));
      setSummary(report.summary);
      setError('');
    } catch (failure) {
      if (failure.name !== 'AbortError') {setError(failure.message); setRows([]); setSummary(null);}
    }
  }, [reportQuery, page.index]);
  useEffect(() => {
    const controller = new AbortController();
    const timer = setTimeout(() => load(controller.signal), 200);
    return () => {clearTimeout(timer); controller.abort();};
  }, [load]);

  async function open(id) {
    setSelectedId(id);
    setHistory(null);
    setMode('');
    try {setHistory(await api(`/settlements/${id}/history`));}
    catch (failure) {setError(failure.message); setHistory([]);}
  }
  async function run(path, body, done, method = 'POST') {
    if (busy) return;
    setBusy(true);
    setError('');
    setMessage('');
    try {
      await api(path, {method, body});
      if (path === '/settlements') setForm(current => ({...current, basisReference: '', totalAmount: '', requestKey: crypto.randomUUID()}));
      setMessage(done);
      setMode('');
      await load();
      if (selectedId) await open(selectedId);
    } catch (failure) {
      setError(failure.message);
    } finally {
      setBusy(false);
    }
  }

  if (!rows) return <Loading/>;
  return <section className="v5-page">
    {canWrite && <div className="v5-toolbar"><button className="button primary" onClick={() => {setSelectedId(null); setMode('create');}}>{t('Создать задолженность')}</button></div>}
    <ExportButtons path="settlements" name="Faiza-Settlements" query={reportQuery} onError={setError}/>
    {summary && <div className="v5-kpis">
      <div className="stat"><span className="stat-label">{t('К получению')}</span><strong className="stat-value">{money(summary.receivableRemaining)} {currency}</strong><small>{t('Просрочено:')} {money(summary.receivableOverdue)}</small></div>
      <div className="stat"><span className="stat-label">{t('К оплате')}</span><strong className="stat-value">{money(summary.payableRemaining)} {currency}</strong><small>{t('Просрочено:')} {money(summary.payableOverdue)}</small></div>
    </div>}
    <div className="v5-toolbar">
      <label className="field"><span>{t('Поиск')}</span><input maxLength={160} value={filters.q} onChange={e => filter('q')(e.target.value)} placeholder={t('Контрагент или документ')}/></label>
      <Select label={t('Направление')} value={filters.direction} onChange={filter('direction')} options={directions} placeholder={t('Все')} required={false}/>
      <Select label={t('Состояние')} value={filters.status} onChange={filter('status')} options={statuses} placeholder={t('Все')} required={false}/>
      <Select label={t('Ответственный')} value={filters.responsibleId} onChange={filter('responsibleId')} options={users.map(x => [x.id, x.fullName])} placeholder={t('Все')} required={false}/>
      <label className="fz-overdue-filter"><input type="checkbox" checked={filters.overdueOnly} onChange={e => filter('overdueOnly')(e.target.checked)}/><span className="fz-overdue-check" aria-hidden="true"><Check size={13}/></span><span>{t('Только просроченные')}</span></label>
    </div>
    {mode === 'create' && <form className="v5-form" onSubmit={e => {e.preventDefault(); run('/settlements', {...form, counterpartyId: Number(form.counterpartyId), branchId: Number(form.branchId) || null, responsibleId: form.responsibleId || null}, t('Задолженность создана.'));}}>
      <Select label={t('Контрагент')} value={form.counterpartyId} onChange={set('counterpartyId')} options={parties.filter(x => x.active).map(x => [x.id, x.name])}/>
      <Select label={t('Направление')} value={form.direction} onChange={set('direction')} options={directions} placeholder=""/>
      <div className="form-row">
        <Select label={t('Филиал')} value={form.branchId} onChange={set('branchId')} options={branches} placeholder={t('Вся организация')} required={false}/>
        <Select label={t('Ответственный')} value={form.responsibleId} onChange={set('responsibleId')} options={users.map(x => [x.id, x.fullName])} placeholder={t('Не назначен')} required={false}/>
      </div>
      <Select label={t('Основание')} value={form.basisType} onChange={set('basisType')} options={Object.entries(basisLabels)} placeholder=""/>
      <label className="field"><span>{t('Номер документа')}</span><input required maxLength={120} value={form.basisReference} onChange={e => set('basisReference')(e.target.value)}/></label>
      <div className="form-row">
        <label className="field"><span>{t('Сумма,')} {currency}</span><input required type="number" min="0.01" step="0.01" value={form.totalAmount} onChange={e => set('totalAmount')(e.target.value)}/></label>
        <label className="field"><span>{t('Срок оплаты')}</span><input required type="date" value={form.dueDate} onChange={e => set('dueDate')(e.target.value)}/></label>
      </div>
      <div className="modal-actions"><button type="button" className="button secondary" onClick={() => setMode('')}>{t('Отмена')}</button><button className="button primary" disabled={busy}>{t('Сохранить')}</button></div>
    </form>}
    {error && <p className="error" role="alert">{error}</p>}
    {message && <p className="form-hint" role="status">{message}</p>}
    <div className="table-scroll"><table>
      <thead><tr><th>{t('Контрагент')}</th><th>{t('Направление')}</th><th>{t('Основание')}</th><th>{t('Сумма')}</th><th>{t('Оплачено')}</th><th>{t('Остаток')}</th><th>{t('Срок')}</th><th>{t('Ответственный')}</th></tr></thead>
      <tbody>{rows.map(x => <tr key={x.id}>
        <td><button className="document-btn" onClick={() => open(x.id)}>{x.counterparty}</button></td>
        <td>{labelOf(directions, x.direction)}</td><td>{basisLabels[x.basisType]} {x.basisReference}</td>
        <td>{money(x.totalAmount)}</td><td>{money(x.paidAmount)}</td><td><strong>{money(x.remaining)}</strong></td>
        <td>{dateText(x.dueDate)}<small>{x.overdue ? t('Просрочена') : labelOf(statuses, x.status)}</small></td><td>{x.responsible || '—'}<small>{x.branch || t('Вся организация')}</small></td>
      </tr>)}</tbody>
    </table>{!rows.length && <div className="empty">{t('Задолженности не найдены.')}</div>}<Pager index={page.index} total={page.total} onChange={index => setPage(current => ({...current, index}))}/></div>
    {selected && <div className="v5-detail">
      <h3>{selected.counterparty}: {labelOf(directions, selected.direction).toLowerCase()}</h3>
      <p>{t('Остаток долга:')} <strong>{money(selected.remaining)} {currency}</strong></p>
      {canWrite && !['paid', 'cancelled'].includes(selected.status) && <Select label={t('Ответственный')} value={selected.responsibleId || ''} onChange={value => run(`/settlements/${selected.id}/responsible`, {responsibleId: value || null}, t('Ответственный изменён.'), 'PUT')} options={users.map(x => [x.id, x.fullName])} placeholder={t('Не назначен')} required={false}/>}
      {selected.cancelReason && <p>{t('Причина отмены')}: {selected.cancelReason}</p>}
      {canCancel && selected.status === 'open' && <button className="button secondary" onClick={() => {setError(''); setMode('cancel');}}>{t('Отменить задолженность')}</button>}
      {mode === 'cancel' && <CancelDialog title={t('Отмена задолженности')} busy={busy} error={error} onClose={() => setMode('')} onSubmit={reason => run(`/settlements/${selected.id}/cancel`, {reason}, t('Задолженность отменена.'))}/>}
      {canWrite && !['paid', 'cancelled'].includes(selected.status) && mode !== 'pay' && <button className="button secondary" onClick={() => setMode('pay')}>{t('Внести оплату')}</button>}
      {mode === 'pay' && <PaymentForm key={selected.id} debt={selected} boxes={boxes} currency={currency} busy={busy} onCancel={() => setMode('')}
        onSubmit={body => run(`/settlements/${selected.id}/allocate`, body, t('Платёж учтён в задолженности.'))}/>}
      <h4>{t('История платежей')}</h4>
      {history === null ? <Loading/> : history.length ? history.map(x => <div className="v5-history" key={x.id}>{money(x.amount)} {currency} · {x.documentNumber}</div>) : <p className="v5-muted">{t('Платежей пока нет.')}</p>}
    </div>}
  </section>;
}
