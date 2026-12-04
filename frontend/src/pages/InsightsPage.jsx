import React, {useState} from 'react';
import {Sparkles, AlertTriangle, Info, CircleAlert, Bot, Send, Boxes, FileSearch} from 'lucide-react';
import {api} from '../services/api.js';
import {money, dateText, today} from '../utils/format.js';
import {useResource, Skeleton, LoadError, Tabs, Badge, quantity} from '../components/DataView.jsx';
import {Empty} from '../components/ui.jsx';
import {t} from '../i18n/index.js';

// AI-аналитика на контрактах Agent 04/03: /api/analytics/finance, /api/analytics/distribution, /api/assistant.
// Каждый вывод показывает алгоритм и источники: статистический сигнал — повод проверить документы, а не вывод о нарушении.

const severity = {
  critical: [t('Критично'), 'danger', CircleAlert], high: [t('Высокий'), 'danger', CircleAlert], warning: [t('Внимание'), 'warn', AlertTriangle],
  medium: [t('Средний'), 'warn', AlertTriangle], info: [t('Сведения'), 'info', Info], low: [t('Низкий'), 'info', Info]
};
const shift = (date, days) => { const d = new Date(date + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + days); return d.toISOString().slice(0, 10); };
const buckets = {current: t('Срок не наступил'), '1-30': t('1–30 дней'), '31-60': t('31–60 дней'), '61-90': t('61–90 дней'), '90+': t('Более 90 дней')};
const periods = [['30', t('30 дней')], ['90', t('90 дней')], ['180', t('180 дней')]];

export function InsightCard({item, onDocument}) {
  const [label, tone, Icon] = severity[item.severity] || [item.severity, 'neutral', Info];
  return <article className={'fz-insight fz-insight-' + tone}>
    <header><span className="fz-insight-icon" aria-hidden="true"><Icon size={18}/></span><h3>{t(item.title)}</h3><Badge tone={tone}>{label}</Badge></header>
    <p>{t(item.explanation)}</p>
    {item.sources?.length > 0 && <ul className="fz-sources" aria-label={t('Источники')}>{item.sources.map(s => <li key={s.type + s.id}>
      {s.type === 'operation' && onDocument ? <button type="button" className="text-btn" onClick={() => onDocument({id: Number(s.id)})}>{s.label}</button> : <span>{s.label}</span>}
      {s.value && <strong>{s.value}</strong>}</li>)}</ul>}
    <footer><FileSearch size={14} aria-hidden="true"/><span>{t('Метод:')} {t(item.algorithm)}</span>{item.from && <span>{dateText(item.from)} – {dateText(item.to)}</span>}</footer>
  </article>;
}

function Assistant() {
  const [status] = useResource('assistant-status', signal => api('/assistant/status', {signal}));
  const [question, setQuestion] = useState(''), [busy, setBusy] = useState(false), [answer, setAnswer] = useState(null), [error, setError] = useState('');
  const ask = async event => {
    event.preventDefault();
    const text = question.trim();
    if (!text || busy) return;
    setBusy(true); setError('');
    try { setAnswer(await api('/assistant/ask', {method: 'POST', body: {question: text}})); }
    catch (failure) { setError(failure.message); }
    finally { setBusy(false); }
  };
  const engine = status.data?.model === 'off' ? t('Шаблоны по данным, без языковой модели') : status.data?.model ? t('Локальная модель') + ' ' + status.data.model : '';
  return <section className="panel fz-assistant" aria-labelledby="assistant-title">
    <div className="panel-heading"><div><h2 id="assistant-title"><Bot size={20} aria-hidden="true"/> {t('Помощник по данным')}</h2>
      <p>{t('Отвечает только по данным, доступным вашей роли. Ничего не изменяет в учёте.')}</p></div>{engine && <Badge tone="neutral">{engine}</Badge>}</div>
    <form onSubmit={ask} className="fz-ask">
      <label className="sr-only" htmlFor="assistant-question">{t('Вопрос помощнику')}</label>
      <input id="assistant-question" value={question} maxLength={500} onChange={e => setQuestion(e.target.value)} placeholder={t('Например: какой остаток в кассах? какие долги просрочены?')}/>
      <button className="button primary" disabled={busy || !question.trim()}><Send size={16} aria-hidden="true"/>{busy ? t('Обработка…') : t('Спросить')}</button>
    </form>
    {error && <p className="error" role="alert">{error}</p>}
    {answer && <div className="fz-answer" role="status">
      <p>{answer.answer}</p>
      {answer.facts?.length > 0 && <dl className="summary-list">{answer.facts.map(f => <div key={f.key}><dt>{f.label}</dt><dd>{f.value}</dd></div>)}</dl>}
      {!answer.intent && answer.supported?.length > 0 && <p className="muted">{t('Поддерживаемые вопросы:')} {answer.supported.join('; ')}</p>}
      <small className="muted">{answer.disclaimer}</small>
    </div>}
  </section>;
}

function Distribution({data}) {
  if (!data.available) return <Empty icon={Boxes} text={data.reason ? t(data.reason) : t('Нет складских данных для анализа.')}/>;
  return <>
    {data.insights.map(item => <InsightCard key={item.code + item.title} item={item}/>)}
    {data.stockouts.length > 0 && <div className="table-scroll"><table className="fz-table"><caption>{t('Риск дефицита')}</caption>
      <thead><tr><th>{t('Товар')}</th><th className="numeric">{t('Доступно')}</th><th className="numeric">{t('Спрос в день')}</th><th className="numeric">{t('Хватит на, дней')}</th><th>{t('Уровень')}</th></tr></thead>
      <tbody>{data.stockouts.map(r => <tr key={r.stock.productId + ':' + r.stock.warehouseId}><td>{r.stock.product}</td><td className="numeric">{quantity(r.stock.available)}</td>
        <td className="numeric">{r.dailyDemand.toFixed(2).replace('.', ',')}</td><td className="numeric">{r.daysOfCover == null ? '—' : Math.floor(r.daysOfCover)}</td><td>{(severity[r.level] && <Badge tone={severity[r.level][1]}>{severity[r.level][0]}</Badge>) || r.level}</td></tr>)}</tbody></table></div>}
    {data.expiry.length > 0 && <div className="table-scroll"><table className="fz-table"><caption>{t('Риск истечения срока годности')}</caption>
      <thead><tr><th>{t('Товар')}</th><th>{t('Годен до')}</th><th className="numeric">{t('Дней осталось')}</th><th className="numeric">{t('Под риском')}</th></tr></thead>
      <tbody>{data.expiry.map(r => <tr key={r.lot.lotId}><td>{r.lot.product}</td><td>{dateText(r.lot.expiryDate)}</td><td className="numeric">{r.daysToExpiry}</td><td className="numeric">{quantity(r.atRisk)}</td></tr>)}</tbody></table></div>}
  </>;
}

export function InsightsPage({onDocument, currency = 'TJS'}) {
  const [days, setDays] = useState('90');
  const [tab, setTab] = useState('finance');
  const to = today(), from = shift(to, 1 - Number(days));
  const [finance, retryFinance] = useResource('fin:' + from, signal => api('/analytics/finance?' + new URLSearchParams({from, to}), {signal}));
  const [distribution, retryDistribution] = useResource('dist:' + from + ':' + tab, signal => tab === 'warehouse' ? api('/analytics/distribution?' + new URLSearchParams({from, to}), {signal}) : Promise.resolve(null));
  const insights = finance.data?.insights || [];
  const order = {critical: 0, high: 0, warning: 1, medium: 1, info: 2, low: 2};
  const sorted = [...insights].sort((a, b) => (order[a.severity] ?? 3) - (order[b.severity] ?? 3));
  const warnings = insights.filter(i => (order[i.severity] ?? 3) <= 1).length;
  return <div className="fz-insights">
    <div className="fz-toolbar">
      <div className="quick-periods" role="group" aria-label={t('Период анализа')}>{periods.map(([id, label]) => <button key={id} type="button" aria-pressed={days === id} onClick={() => setDays(id)}>{label}</button>)}</div>
      <span className="muted">{dateText(from)} – {dateText(to)}</span>
    </div>
    <Tabs label={t('Направление анализа')} value={tab} onChange={setTab} tabs={[['finance', t('Финансы'), finance.status === 'success' ? insights.length : null], ['warehouse', t('Склад')], ['assistant', t('Помощник')]]}/>
    {tab === 'finance' && (finance.status === 'loading' ? <Skeleton rows={3}/> : finance.status === 'error' ? <LoadError error={finance.error} onRetry={retryFinance}/> : <>
      <section className="fz-kpis" aria-label={t('Сводка анализа')}>
        <div className="fz-kpi"><span>{t('Сигналов найдено')}</span><strong>{insights.length}</strong></div>
        <div className="fz-kpi"><span>{t('Требуют проверки')}</span><strong className={warnings ? 'fz-negative' : ''}>{warnings}</strong></div>
        {(finance.data.forecasts || []).slice(0, 1).map(f => <div className="fz-kpi" key={f.currency}><span>{t('Остаток сейчас')}, {f.currency}</span><strong>{money(String(f.currentBalance))}</strong>
          <small>{f.gap?.sufficient === false || f.gap?.firstGapDate ? t('Возможен кассовый разрыв:') + ' ' + dateText(f.gap.firstGapDate) : t('Кассовый разрыв в горизонте прогноза не ожидается')}</small></div>)}
      </section>
      {finance.data.aging?.length > 0 && <section className="panel"><div className="panel-heading"><h2>{t('Возраст задолженностей')}</h2></div>
        <dl className="fz-aging">{finance.data.aging.map(b => <div key={b.bucket}><dt>{buckets[b.bucket] || b.bucket}</dt><dd>{money(String(b.amount))} {currency}</dd><small>{t('Документов:')} {b.count}</small></div>)}</dl></section>}
      <section className="fz-insight-list" aria-label={t('Сигналы')}>{sorted.length ? sorted.map(item => <InsightCard key={item.code + item.title} item={item} onDocument={onDocument}/>) :
        <Empty icon={Sparkles} text={t('За выбранный период отклонений не найдено.')}/>}</section>
      {finance.data.truncated && <p className="muted">{t('Показана часть сигналов: данных за период слишком много. Сократите период.')}</p>}
      <p className="fz-disclaimer">{t(finance.data.disclaimer)}</p>
    </>)}
    {tab === 'warehouse' && (distribution.status === 'loading' ? <Skeleton rows={3}/> : distribution.status === 'error' ? <LoadError error={distribution.error} onRetry={retryDistribution}/> :
      distribution.data && <section className="panel"><Distribution data={distribution.data}/><p className="fz-disclaimer">{t(distribution.data.disclaimer)}</p></section>)}
    {tab === 'assistant' && <Assistant/>}
  </div>;
}
