import React, {useCallback, useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {Dialog} from '../components/Dialog';
import {Field} from '../components/ui';
import {Loading} from '../components/PageParts.jsx';
import {ExportButtons, usePeriod} from '../components/Finance.jsx';
import {t} from '../i18n/index.js';
import {StatusBadge} from '../components/StatusBadge.jsx';

export function BranchesPage({admin, onChange}) {
  const [rows, setRows] = useState(null);
  const [boxes, setBoxes] = useState([]);
  const [form, setForm] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [period, periodInputs] = usePeriod();
  const load = useCallback(async signal => {
    try {
      const [branches, cashboxes] = await Promise.all([api('/branches', {signal}), api('/cashboxes', {signal})]);
      setRows(branches);
      setBoxes(cashboxes);
    } catch (failure) {
      if (failure.name !== 'AbortError') {setError(failure.message); setRows([]);}
    }
  }, []);
  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  function edit(value) {
    setError('');
    setForm(value);
  }
  async function save(event) {
    event.preventDefault();
    setBusy(true);
    setError('');
    try {
      await api(form.id ? `/branches/${form.id}` : '/branches', {
        method: form.id ? 'PATCH' : 'POST',
        body: {code: form.code, name: form.name, city: form.city, active: form.active}
      });
      setForm(null);
      await load();
      onChange?.();
    } catch (failure) {
      setError(failure.message);
    } finally {
      setBusy(false);
    }
  }

  if (!rows) return <Loading/>;
  return <section className="v5-page">
    <div className="v5-toolbar"><span>{t('Филиалов:')} {rows.length}</span>
      {admin && <button className="button primary" onClick={() => edit({code: '', name: '', city: '', active: true})}>{t('Добавить филиал')}</button>}
    </div>
    <div className="table-filters report-period">{periodInputs}</div>
    {error && !form && <div className="error" role="alert">{error}</div>}
    <div className="v5-cards">{rows.map(branch => {
      const own = boxes.filter(x => x.branchId === branch.id);
      return <article className="v5-card" key={branch.id}>
        <div className="v5-card-top"><div><small>{branch.code}</small><h3>{branch.name}</h3><p>{branch.city}</p></div>
          <StatusBadge status={branch.active ? 'active' : 'inactive'}/></div>
        <strong>{t('Касс:')} {own.length}</strong>
        <div className="v5-muted">{own.map(x => x.name).join(' · ') || t('Доступных касс нет')}</div>
        {own.length > 0 && <ExportButtons path="branch" name={`Faiza-Branch-${branch.code}`} query={new URLSearchParams({...period, branchId: branch.id}).toString()} onError={setError}/>}
        {admin && <button className="text-btn" onClick={() => edit({...branch})}>{t('Изменить')}</button>}
      </article>;
    })}</div>
    {form && <Dialog title={form.id ? t('Редактировать филиал') : t('Новый филиал')} busy={busy} onClose={() => setForm(null)}
      footer={<><button type="button" className="button secondary" disabled={busy} onClick={() => setForm(null)}>{t('Отмена')}</button><button form="branch-form" className="button primary" disabled={busy}>{t('Сохранить')}</button></>}>
      <form id="branch-form" onSubmit={save}>
        {error && <div className="error" role="alert">{error}</div>}
        <Field label={t('Код')}><input required minLength={2} maxLength={24} disabled={Boolean(form.id)} value={form.code} onChange={e => setForm({...form, code: e.target.value})}/></Field>
        <Field label={t('Название')}><input required maxLength={160} value={form.name} onChange={e => setForm({...form, name: e.target.value})}/></Field>
        <Field label={t('Город')}><input required maxLength={100} value={form.city} onChange={e => setForm({...form, city: e.target.value})}/></Field>
        {form.id && <Field label={t('Состояние')}><select value={String(form.active)} onChange={e => setForm({...form, active: e.target.value === 'true'})}><option value="true">{t('Активен')}</option><option value="false">{t('Отключён')}</option></select></Field>}
      </form>
    </Dialog>}
  </section>;
}
