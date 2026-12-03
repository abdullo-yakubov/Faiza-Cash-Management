import React, {useCallback, useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {dateText, money, today} from '../utils/format.js';
import {Loading, Select, boxOptions} from '../components/PageParts.jsx';
import {ExportButtons, usePeriod} from '../components/Finance.jsx';
import {Pager} from '../components/ui.jsx';
import {t} from '../i18n/index.js';

const emptyForm = () => ({sourceCashboxId: '', targetCashboxId: '', amount: '', description: '', date: today(), requestKey: crypto.randomUUID()});

export function TransfersPage({boxes, currency = 'TJS', admin = false, canWrite = false}) {
  const [rows, setRows] = useState(null);
  const [filterBox, setFilterBox] = useState(admin ? 'all' : String(boxes[0]?.id || ''));
  const [form, setForm] = useState(emptyForm);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [page, setPage] = useState({index: 1, total: 0});
  const [period, periodInputs] = usePeriod();
  const reportQuery = new URLSearchParams({...period, ...(filterBox === 'all' ? {} : {cashboxId: filterBox})}).toString();
  useEffect(() => setPage(current => ({...current, index: 1})), [reportQuery]);
  const set = name => value => setForm(current => ({...current, [name]: value}));

  const load = useCallback(async signal => {
    if (!filterBox) {setRows([]); return;}
    try {
      const result = await api(`/transfers?${reportQuery}&page=${page.index}&pageSize=15`, {signal});
      setRows(result.items);
      setPage(current => ({...current, total: result.total}));
      setError('');
    } catch (failure) {
      if (failure.name !== 'AbortError') {setError(failure.message); setRows([]);}
    }
  }, [filterBox, reportQuery, page.index]);
  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  async function submit(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setMessage('');
    try {
      const result = await api('/transfers', {method: 'POST', body: {...form, sourceCashboxId: Number(form.sourceCashboxId), targetCashboxId: Number(form.targetCashboxId)}});
      setMessage(`${t('Перевод №')} ${result.id} ${t('проведён.')}`);
      setForm(current => ({...current, amount: '', description: '', requestKey: crypto.randomUUID()}));
      await load();
    } catch (failure) {
      setMessage(failure.message);
    } finally {
      setBusy(false);
    }
  }

  const boxName = id => boxes.find(x => x.id === id)?.name || `${t('Касса №')} ${id}`;
  return <section className="v5-page">
    {canWrite && <div className="v5-two">
      <form className="v5-form" onSubmit={submit}>
        <Select label={t('Откуда')} value={form.sourceCashboxId} onChange={set('sourceCashboxId')} options={boxOptions(boxes)}/>
        <Select label={t('Куда')} value={form.targetCashboxId} onChange={set('targetCashboxId')} options={boxOptions(boxes.filter(x => String(x.id) !== form.sourceCashboxId))}/>
        <div className="form-row">
          <label className="field"><span>{t('Сумма,')} {currency}</span><input required min="0.01" step="0.01" type="number" value={form.amount} onChange={e => set('amount')(e.target.value)}/></label>
          <label className="field"><span>{t('Дата')}</span><input required type="date" max={today()} value={form.date} onChange={e => set('date')(e.target.value)}/></label>
        </div>
        <label className="field"><span>{t('Основание')}</span><textarea required maxLength={500} value={form.description} onChange={e => set('description')(e.target.value)}/></label>
        <button className="button primary" disabled={busy}>{busy ? t('Проведение…') : t('Провести перевод')}</button>
        {message && <p className="form-hint" role="status">{message}</p>}
      </form>
      <div className="v5-note"><h3>{t('Условия проведения')}</h3><p>{t('В обеих кассах должна быть открыта смена. Расход и приход создаются одновременно. Ошибочный перевод исправляется обратным переводом.')}</p></div>
    </div>}
    <Select label={t('Касса в истории')} value={filterBox} onChange={setFilterBox} placeholder="" options={[...(admin ? [['all', t('Все кассы')]] : []), ...boxes.map(x => [x.id, x.name])]}/>
    <div className="table-filters report-period">{periodInputs}<ExportButtons path="transfers" name="Faiza-Transfers" query={reportQuery} onError={setError}/></div>
    {error && <p className="error" role="alert">{error}</p>}
    {rows === null ? <Loading/> : rows.length === 0 ? <div className="empty">{t('Переводов пока нет.')}</div> :
      <div className="table-scroll"><table>
        <thead><tr><th>{t('Перевод')}</th><th>{t('Маршрут')}</th><th>{t('Сумма')}</th><th>{t('Основание')}</th><th>{t('Документы')}</th></tr></thead>
        <tbody>{rows.map(x => <tr key={x.id}>
          <td><strong>№ {x.id}</strong><small>{dateText(x.date)}</small></td>
          <td>{boxName(x.sourceCashboxId)} → {boxName(x.targetCashboxId)}</td>
          <td>{money(x.amount)} {currency}</td><td className="details-text">{x.description}</td>
          <td><small>{t('Расход №')} {x.sourceOperationId}{t(', приход №')} {x.targetOperationId}</small></td>
        </tr>)}</tbody>
      </table><Pager index={page.index} total={page.total} onChange={index => setPage(current => ({...current, index}))}/></div>}
  </section>;
}
