import React, {useCallback, useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {dateTimeText, money} from '../utils/format.js';
import {RepresentativeReport} from '../components/RepresentativeReport.jsx';
import {Loading, Select, basisLabels, boxOptions} from '../components/PageParts.jsx';
import {CancelDialog} from '../components/Finance.jsx';
import {t} from '../i18n/index.js';

const statuses = {collected: [t('У представителя'), 'draft'], handed_over: [t('Передано кассиру'), 'draft'], accepted: [t('Принято в кассу'), 'posted'], cancelled: [t('Отменено'), 'archived']};

export function RepresentativesPage({users, parties, boxes, currency = 'TJS', userId, canCreate, canAccept, canCancel, canReport}) {
  const [rows, setRows] = useState(null);
  const [form, setForm] = useState(() => ({representativeId: '', counterpartyId: '', basisType: 'order', basisReference: '', amount: '', cashboxId: '', requestKey: crypto.randomUUID()}));
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const [cancelling, setCancelling] = useState(null);
  const set = name => value => setForm(current => ({...current, [name]: value}));
  const load = useCallback(async signal => {
    try {
      setRows(await api('/representative-receipts', {signal}));
    } catch (failure) {
      if (failure.name !== 'AbortError') {setMessage(failure.message); setRows([]);}
    }
  }, []);
  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  async function run(path, body, done) {
    if (busy) return false;
    setBusy(true);
    try {
      await api(path, {method: 'POST', body});
      setMessage(done);
      await load();
      return true;
    } catch (failure) {
      setMessage(failure.message);
      return false;
    } finally {
      setBusy(false);
    }
  }
  async function save(event) {
    event.preventDefault();
    const body = {...form, counterpartyId: Number(form.counterpartyId), cashboxId: Number(form.cashboxId)};
    if (await run('/representative-receipts', body, t('Получение денег зарегистрировано.')))
      setForm(current => ({...current, amount: '', basisReference: '', requestKey: crypto.randomUUID()}));
  }

  return <section className="v5-page">
    {cancelling && <CancelDialog title={`${t('Отмена расписки №')} ${cancelling}`} busy={busy} error={message} onClose={() => setCancelling(null)}
      onSubmit={async reason => {if (await run(`/representative-receipts/${cancelling}/cancel`, {reason}, t('Расписка отменена.'))) setCancelling(null);}}/>}
    <p className="v5-note">{t('Представитель получает деньги в торговой точке и передаёт их кассиру. При приёме система проводит приходный документ в открытой смене. Это учебная модель, внутренний регламент компании не опубликован.')}</p>
    {canCreate && <form className="v5-form" onSubmit={save}>
      <div className="form-row">
        <Select label={t('Торговый представитель')} value={form.representativeId} onChange={set('representativeId')} options={users.map(x => [x.id, x.fullName])}/>
        <Select label={t('Касса')} value={form.cashboxId} onChange={set('cashboxId')} options={boxOptions(boxes)}/>
      </div>
      <div className="form-row">
        <Select label={t('Торговая точка')} value={form.counterpartyId} onChange={set('counterpartyId')} options={parties.filter(x => x.kind === 'client' && x.active).map(x => [x.id, x.name])}/>
        <Select label={t('Основание')} value={form.basisType} onChange={set('basisType')} options={Object.entries(basisLabels)} placeholder=""/>
      </div>
      <div className="form-row">
        <label className="field"><span>{t('Номер заказа или поставки')}</span><input required maxLength={120} value={form.basisReference} onChange={e => set('basisReference')(e.target.value)}/></label>
        <label className="field"><span>{t('Сумма,')} {currency}</span><input required type="number" min="0.01" step="0.01" value={form.amount} onChange={e => set('amount')(e.target.value)}/></label>
      </div>
      <button className="button primary" disabled={busy}>{t('Зарегистрировать получение')}</button>
    </form>}
    {message && <p role="status" className="form-hint">{message}</p>}
    {rows === null ? <Loading/> : <div className="table-scroll"><table>
      <thead><tr><th>{t('Расписка')}</th><th>{t('Представитель')}</th><th>{t('Торговая точка')}</th><th>{t('Сумма')}</th><th>{t('Состояние')}</th><th>{t('Действие')}</th></tr></thead>
      <tbody>{rows.map(x => {
        const [label, style] = statuses[x.status] || [x.status, 'draft'];
        return <tr key={x.id}>
          <td><strong>№ {x.id}</strong><small>{dateTimeText(x.createdAt)}</small></td>
          <td>{x.representative}</td><td>{x.counterparty}<small>{basisLabels[x.basisType]} {x.basisReference}</small></td>
          <td>{money(x.amount)} {currency}</td>
          <td><span className={'badge ' + style}>{label}</span>{(x.documentNumber || x.cancelReason) && <small>{x.documentNumber || x.cancelReason}</small>}</td>
          <td>
            {x.status === 'collected' && canCreate && <button className="text-btn" disabled={busy} onClick={() => run(`/representative-receipts/${x.id}/handover`, undefined, t('Передача кассиру отмечена.'))}>{t('Передать кассиру')}</button>}
            {x.status === 'handed_over' && canAccept && x.representativeId !== userId && <button className="text-btn" disabled={busy} onClick={() => run(`/representative-receipts/${x.id}/accept`, undefined, t('Деньги приняты, приходный документ проведён.'))}>{t('Принять в кассу')}</button>}
            {['collected', 'handed_over'].includes(x.status) && canCancel && x.representativeId !== userId && <button className="text-btn" disabled={busy} onClick={() => {setMessage(''); setCancelling(x.id);}}>{t('Отменить')}</button>}
          </td>
        </tr>;
      })}</tbody>
    </table>{!rows.length && <div className="empty">{t('Расписок пока нет.')}</div>}</div>}
    {canReport && <RepresentativeReport currency={currency} revision={rows}/>}
  </section>;
}
