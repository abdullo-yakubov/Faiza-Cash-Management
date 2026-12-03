import React, {useEffect, useState} from 'react';
import {api} from '../services/api.js';
import {money, monthStart, today} from '../utils/format.js';
import {Loading} from './PageParts.jsx';
import {ExportButtons} from './Finance.jsx';
import {t} from '../i18n/index.js';

export function RepresentativeReport({currency, revision}) {
  const [period, setPeriod] = useState(() => ({from: monthStart(), to: today()}));
  const [report, setReport] = useState(null);
  const [error, setError] = useState('');
  const query = new URLSearchParams(period).toString();
  useEffect(() => {
    const controller = new AbortController();
    setError('');
    api('/reports/representatives?' + query, {signal: controller.signal})
      .then(setReport)
      .catch(failure => {if (failure.name !== 'AbortError') setError(failure.message);});
    return () => controller.abort();
  }, [query, revision]);
  const set = name => event => event.target.value && setPeriod(current => ({...current, [name]: event.target.value}));
  const cells = row => <><td className="numeric">{row.count}</td>{['collected', 'handedOver', 'accepted', 'onHand', 'awaiting'].map(name => <td key={name} className="numeric">{money(row[name])}</td>)}</>;

  return <section className="panel">
    <div className="panel-heading"><div><h2>{t('Отчёт по представителям')}</h2><p>{t('Движение за период и остатки на его конец,')} {currency}</p></div>
      <ExportButtons path="representatives" name="Faiza-Representatives" query={query} onError={setError}/></div>
    <div className="table-filters report-period">
      <label>{t('Начало периода')}<input type="date" value={period.from} max={period.to} onChange={set('from')}/></label>
      <label>{t('Конец периода')}<input type="date" value={period.to} min={period.from} max={today()} onChange={set('to')}/></label>
    </div>
    {error && <p className="error" role="alert">{error}</p>}
    {!report ? !error && <Loading/> : <div className="table-scroll"><table>
      <thead><tr><th>{t('Представитель')}</th><th className="numeric">{t('Расписок')}</th><th className="numeric">{t('Собрано')}</th><th className="numeric">{t('Передано кассиру')}</th><th className="numeric">{t('Принято в кассу')}</th><th className="numeric">{t('У представителя на конец')}</th><th className="numeric">{t('Ждёт приёма на конец')}</th></tr></thead>
      <tbody>{report.items.map(row => <tr key={row.id}><td><strong>{row.name}</strong></td>{cells(row)}</tr>)}</tbody>
      {report.items.length > 0 && <tfoot><tr><td><strong>{t('Итого')}</strong></td>{cells(report.total)}</tr></tfoot>}
    </table>{!report.items.length && <div className="empty">{t('За период движений и остатков нет.')}</div>}</div>}
  </section>;
}
