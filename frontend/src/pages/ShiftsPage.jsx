import React, {useCallback, useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {dateText, money, today} from '../utils/format.js';
import {Select, boxOptions} from '../components/PageParts.jsx';
import {ExportButtons, usePeriod} from '../components/Finance.jsx';
import {t} from '../i18n/index.js';

export function ShiftsPage({boxes, currency = 'TJS', canWrite}) {
  const [box, setBox] = useState(String(boxes[0]?.id || ''));
  const [rows, setRows] = useState([]);
  const [open, setOpen] = useState(null);
  const [balance, setBalance] = useState(null);
  // null — кассир ещё не вводил сумму, поле показывает остаток по документам.
  const [opening, setOpening] = useState(null);
  const [closing, setClosing] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [note, setNote] = useState('');
  const [mismatch, setMismatch] = useState(false);
  const [period, periodInputs] = usePeriod();
  const reportQuery = new URLSearchParams({...period, cashboxId: box}).toString();

  const load = useCallback(async signal => {
    if (!box) return;
    try {
      const [report, shifts, current] = await Promise.all([api(`/reports/shifts?${reportQuery}&pageSize=100`, {signal}), api(`/shifts?cashboxId=${box}`, {signal}), api(`/cashboxes/${box}/balance`, {signal})]);
      setRows(report.items);
      setOpen(shifts.find(x => x.status === 'open') || null);
      setBalance(current.balance);
    } catch (error) {
      if (error.name !== 'AbortError') setMessage(error.message);
    }
  }, [box, reportQuery]);
  useEffect(() => {
    const controller = new AbortController();
    setMessage(''); setMismatch(false); setOpening(null);
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  async function run(path, body, done) {
    if (busy) return;
    setBusy(true);
    try {
      await api(path, {method: 'POST', body});
      setMessage(done);
      setClosing('');
      setOpening(null);
      setNote('');
      setMismatch(false);
      await load();
    } catch (error) {
      setMismatch(error.code === 'closing_mismatch');
      setMessage(error.message);
    } finally {
      setBusy(false);
    }
  }

  const current = open?.cashboxId === Number(box) ? open : null;
  return <section className="v5-page">
    <div className="v5-toolbar">
      <Select label={t('Касса')} value={box} onChange={setBox} options={boxOptions(boxes)} placeholder=""/>
      <span className={'badge ' + (current ? 'posted' : 'draft')}>{current ? t('Смена открыта') : t('Смена закрыта')}</span>
    </div>
    {balance !== null && <p>{t('Остаток по документам:')} <strong>{money(balance)} {currency}</strong></p>}
    {canWrite && !current && <form className="v5-form" onSubmit={e => {
      e.preventDefault();
      run('/shifts/open', {cashboxId: Number(box), date: today(), openingBalance: opening ?? balance}, t('Смена открыта'));
    }}>
      <label className="field"><span>{t('Начальный остаток,')} {currency}</span><input required type="number" min="0" step="0.01" value={opening ?? balance ?? ''} onChange={e => setOpening(e.target.value)}/></label>
      <button className="button primary" disabled={busy || !box}>{t('Открыть смену')}</button>
    </form>}
    {current && canWrite && <form className="v5-form" onSubmit={e => {
      e.preventDefault();
      run(`/shifts/${current.id}/close`, {closingBalance: closing, note}, t('Смена закрыта'));
    }}>
      <h3>{t('Текущая смена №')} {current.id} {t('от')} {dateText(current.date)}</h3>
      <label className="field"><span>{t('Фактический остаток после пересчёта,')} {currency}</span><input required type="number" min="0" step="0.01" value={closing} onChange={e => setClosing(e.target.value)}/></label>
      <label className="field"><span>{t('Причина расхождения')}</span><input required={mismatch} maxLength={500} value={note} onChange={e => setNote(e.target.value)} placeholder={t('Заполните, если сумма не совпала')}/></label>
      <button className="button primary" disabled={busy}>{t('Закрыть смену')}</button>
    </form>}
    {message && <p className="form-hint" role="status">{message}</p>}
    <div className="table-filters report-period">{periodInputs}<ExportButtons path="shifts" name="Faiza-Shifts" query={reportQuery} onError={setMessage}/></div>
    <div className="table-scroll"><table>
      <thead><tr><th>{t('Смена')}</th><th>{t('Состояние')}</th><th className="numeric">{t('Открытие')}</th><th className="numeric">{t('Приход')}</th><th className="numeric">{t('Расход')}</th><th className="numeric">{t('По документам')}</th><th className="numeric">{t('Фактически')}</th><th>{t('Расхождение')}</th><th>{t('Сотрудники')}</th></tr></thead>
      <tbody>{rows.map(x => <tr key={x.id}>
        <td><strong>№ {x.id}</strong><small>{dateText(x.date)}</small></td>
        <td><span className={'badge ' + (x.status === 'open' ? 'posted' : 'draft')}>{x.status === 'open' ? t('Открыта') : t('Закрыта')}</span></td>
        {['opening', 'income', 'expense', 'expected', 'actual'].map(name => <td className="numeric" key={name}>{money(x[name])}</td>)}<td>{money(x.difference)}<small>{x.note}</small></td><td><small>{x.openedBy}</small>{x.closedBy && <small>{x.closedBy}</small>}</td>
      </tr>)}</tbody>
    </table>{!rows.length && <div className="empty">{t('За выбранный период смен нет.')}</div>}</div>
  </section>;
}
