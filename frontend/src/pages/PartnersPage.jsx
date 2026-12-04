import React, {useMemo, useState} from 'react';
import {ExternalLink, Search} from 'lucide-react';
import {partners, evidence, kinds, checkedAt} from '../data/company.js';
import {t} from '../i18n/index.js';

export function PartnersPage(){
  const [query,setQuery]=useState(''); const [kind,setKind]=useState('');
  const rows=useMemo(()=>partners.filter(p=>(!kind||p.kind===kind)&&(!query||[p.name,p.owner,p.country,p.category].join(' ').toLowerCase().includes(query.toLowerCase()))),[query,kind]);
  return <section className="panel partners-page"><div className="panel-heading"><div><h2>{t('Реестр партнёров и брендов')}</h2><p className="muted">{rows.length} {t('записей')} · {t('проверено')} {checkedAt}</p></div></div><div className="table-filters"><label className="search-label"><span>{t('Поиск')}</span><span className="search"><Search size={16}/><input value={query} onChange={e=>setQuery(e.target.value)} placeholder={t('Название, владелец или категория')}/></span></label><label className="search-label"><span>{t('Тип')}</span><select value={kind} onChange={e=>setKind(e.target.value)}><option value="">{t('Все типы')}</option>{Object.entries(kinds).map(([id,label])=><option key={id} value={id}>{label}</option>)}</select></label></div><div className="table-scroll"><table><thead><tr><th>{t('Партнёр')}</th><th>{t('Владелец')}</th><th>{t('Страна')}</th><th>{t('Категория')}</th><th>{t('Доказательство')}</th><th>{t('Источник')}</th></tr></thead><tbody>{rows.map(p=><tr key={p.id}><td><strong>{p.name}</strong><small>{p.note}</small></td><td>{p.owner||'—'}</td><td>{p.country||'—'}</td><td>{p.category||'—'}</td><td><span className="badge posted">{evidence[p.evidence]?.label||p.evidence}</span></td><td><a className="text-btn" href={p.source} target="_blank" rel="noreferrer"><ExternalLink size={13}/>{t('Открыть')}</a></td></tr>)}</tbody></table>{!rows.length&&<p className="empty">{t('Ничего не найдено.')}</p>}</div></section>;
}
