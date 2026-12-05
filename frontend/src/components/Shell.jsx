import React, {useEffect, useMemo, useRef, useState} from 'react';
import {LayoutDashboard, UserRound, Refrigerator, Gauge, Landmark, PiggyBank, BadgeCheck, ShoppingCart, Package, Boxes, ClipboardList, Warehouse, Sparkles, Building, FolderTree, ReceiptText, ClipboardCheck, Clock, ArrowLeftRight, HandCoins, FileText, Building2, Truck, Wallet, Handshake, Tags, History,
  UsersRound, Database, Settings, ShieldCheck, LogOut, LockKeyhole, Bell, Search, ArrowLeft, ArrowRight, Sun, Moon, Monitor, ChevronDown, Menu, X, CornerDownLeft,
  ShieldAlert, SearchX, KeyRound, Megaphone, Store, Route, ContactRound} from 'lucide-react';
import {api} from '../services/api.js';
import {useServerClock} from '../hooks/useWorkplace.js';
import {canSee, erpOnly} from '../app/access.js';
import {rolesText, dateTimeText, money} from '../utils/format.js';
import {PasswordInput} from './PasswordInput.jsx';
import {Brand, ProjectNotice} from './ui.jsx';
import {Avatar} from './Avatar.jsx';
import {ProfileDialog} from './ProfileDialog.jsx';
import {setAvatarVersion, useAvatarSrc} from '../hooks/useAvatar.js';
import {t, language, languages, locale, switchLanguage} from '../i18n/index.js';

// Разделы меню по направлениям FAIZA V10. Иконки — один набор Lucide: одна метафора на одно понятие.
export const navigation = [
  {label: t('Главная'), items: [['overview', t('Обзор кассы'), LayoutDashboard], ['dashboard', t('Панель показателей'), Gauge]]},
  {label: t('Финансы'), items: [
    ['operations', t('Операции'), ReceiptText], ['approvals', t('Согласования'), ClipboardCheck], ['shifts', t('Кассовые смены'), Clock],
    ['transfers', t('Переводы'), ArrowLeftRight], ['debts', t('Задолженности'), HandCoins], ['cashboxes', t('Кассы'), Wallet],
    ['banks', t('Банки и счета'), Landmark], ['budgets', t('Бюджеты'), PiggyBank]]},
  {label: t('Торговля'), items: [
    ['counterparties', t('Контрагенты'), Handshake], ['partners', t('Партнёры'), BadgeCheck], ['catalog', t('Бренды и производители'), Tags],
    ['profiles', t('Профили партнёров'), UsersRound], ['purchases', t('Закупки'), ShoppingCart],
    ['sales', t('Продажи'), Store], ['representatives', t('Торговые представители'), ContactRound]]},
  {label: t('Склад'), items: [
    ['products', t('Товары'), Package], ['stock', t('Остатки и партии'), Boxes], ['stockdocs', t('Складские документы'), ClipboardList],
    ['warehouses', t('Склады'), Warehouse]]},
  {label: t('Аналитика'), items: [['insights', t('AI-аналитика'), Sparkles], ['reports', t('Отчёты'), FileText]]},
  {label: t('Дистрибуция'), items: [['logistics', t('Логистика'), Route], ['marketing', t('Маркетинг'), Megaphone], ['equipment', t('Торговое оборудование'), Refrigerator]]},
  {label: t('Настройки'), items: [
    ['company', t('О компании'), Building], ['branches', t('Филиалы'), Building2], ['categories', t('Категории'), FolderTree],
    ['users', t('Сотрудники'), UsersRound], ['audit', t('Журнал аудита'), History], ['backups', t('Резервные копии'), Database],
    ['settings', t('Настройки'), Settings], ['security', t('Безопасность'), ShieldCheck]]}
];
export const titles = Object.fromEntries(navigation.flatMap(group => group.items.map(([id, title]) => [id, title])));
const groupOf = Object.fromEntries(navigation.flatMap(group => group.items.map(([id]) => [id, group.label])));
export const iconOf = Object.fromEntries(navigation.flatMap(group => group.items.map(([id, , Icon]) => [id, Icon])));

export function Sidebar({user, org, page, open, onGo, onClose}) {
  const groups = navigation.map(group => ({...group, items: group.items.filter(([id]) => canSee(id, user.roles))})).filter(group => group.items.length);
  return <>
    {open && <button className="menu-scrim" aria-label={t('Закрыть меню')} onClick={onClose}/>}
    <aside className={'sidebar fc-sidebar' + (open ? ' open' : '')} aria-label={t('Основная навигация')}>
      <div className="fc-sidebar-head"><Brand/><button className="icon-btn fc-only-mobile" aria-label={t('Закрыть меню')} title={t('Закрыть меню')} onClick={onClose}><X size={20}/></button></div>
      <div className="workspace"><span className="workspace-icon"><Building2 size={18}/></span><div><strong>{org.name}</strong><small>{t('Управление предприятием')}</small></div></div>
      <nav>{groups.map(group => <div key={group.label} className="nav-group"><div className="nav-label">{group.label}</div>
        {group.items.map(([id, label, Icon]) => <a key={id} className={page === id ? 'active' : ''} href={'#/' + id} aria-current={page === id ? 'page' : undefined}
          onClick={e => { if (e.ctrlKey || e.metaKey || e.shiftKey || e.button === 1) return; e.preventDefault(); onGo(id); }}><span className="fc-nav-icon"><Icon size={18} aria-hidden="true"/></span>{label}</a>)}</div>)}</nav>
      <ProjectNotice className="fz-sidebar-notice"/>
    </aside>
  </>;
}

function Clock24() {
  const now = useServerClock();
  const date = new Date(now);
  const time = new Intl.DateTimeFormat(locale, {timeZone: 'Asia/Dushanbe', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23'}).format(date);
  const day = new Intl.DateTimeFormat(locale, {timeZone: 'Asia/Dushanbe', weekday: 'short', day: 'numeric', month: 'short'}).format(date);
  const hour = Number(new Intl.DateTimeFormat('en-US', {timeZone: 'Asia/Dushanbe', hour: '2-digit', hourCycle: 'h23'}).format(date));
  return <div className={'fc-clock' + (hour >= 19 || hour < 6 ? ' is-night' : '')} title={t('Время Душанбе (UTC+5) по часам сервера')}>
    <span className="fc-clock-icon" aria-hidden="true"><Clock size={17}/></span>
    <time dateTime={date.toISOString()}><strong>{time}</strong><span>{day} · {t('Душанбе')}</span></time>
  </div>;
}

// Меню-кнопка с закрытием по Escape и щелчку снаружи.
function Dropdown({label, title, icon, children, className = '', badge}) {
  const [open, setOpen] = useState(false), ref = useRef(null);
  useEffect(() => {
    if (!open) return;
    const outside = e => { if (!ref.current?.contains(e.target)) setOpen(false); };
    const key = e => { if (e.key === 'Escape') { setOpen(false); ref.current?.querySelector('button')?.focus(); } };
    document.addEventListener('pointerdown', outside); document.addEventListener('keydown', key);
    return () => { document.removeEventListener('pointerdown', outside); document.removeEventListener('keydown', key); };
  }, [open]);
  return <div className={'fc-menu ' + className} ref={ref}>
    <button type="button" className="fc-menu-trigger" aria-haspopup="true" aria-expanded={open} aria-label={title} title={title} onClick={() => setOpen(v => !v)}>
      {icon}{label}{badge ? <span className="fc-badge-count" aria-hidden="true">{badge}</span> : null}{label && <ChevronDown size={14} aria-hidden="true"/>}
    </button>
    {open && <div className="fc-menu-panel" role="menu" onClick={e => { if (e.target.closest('[data-close]')) setOpen(false); }}>{children}</div>}
  </div>;
}

const noticeTitles = {overdue_debt: t('Просроченные задолженности'), cash_limit: t('Превышен лимит кассы'), shift_discrepancy: t('Расхождения при закрытии смен'), backup_failed: t('Ошибка резервного копирования')};
const noticePage = {overdue_debt: 'debts', cash_limit: 'cashboxes', shift_discrepancy: 'shifts', backup_failed: 'backups'};

function Notifications({onGo}) {
  const [items, setItems] = useState(null);
  useEffect(() => {
    let active = true;
    const load = () => api('/notifications', {background: true}).then(list => active && setItems(Array.isArray(list) ? list : [])).catch(() => active && setItems(null));
    load();
    const timer = setInterval(load, 120_000);
    return () => { active = false; clearInterval(timer); };
  }, []);
  const count = items?.length || 0;
  return <Dropdown className="fc-notifications" title={count ? t('Уведомления') + ': ' + count : t('Уведомления')} icon={<Bell size={19} aria-hidden="true"/>} badge={count || null}>
    <div className="fc-menu-title">{t('Уведомления')}</div>
    {items === null ? <p className="fc-menu-empty">{t('Не удалось загрузить уведомления.')}</p> : !count ? <p className="fc-menu-empty">{t('Новых уведомлений нет.')}</p> :
      items.map((item, i) => <button key={item.code + i} type="button" role="menuitem" data-close className={'fc-notice ' + (item.severity || 'warning')} onClick={() => noticePage[item.code] && onGo(noticePage[item.code])}>
        <strong>{noticeTitles[item.code] || t('Уведомление')}</strong>{language === 'ru' && <span>{item.message}</span>}
      </button>)}
  </Dropdown>;
}

export function Header({user, page, route, boxes, theme, onTheme, onGo, onMenu, menuOpen, onLock, lockSupported, onLogout, onSearch, busy}) {
  const box = boxes.find(b => String(b.id) === route.box);
  const [shift, setShift] = useState(null);
  useEffect(() => {
    if (!box) { setShift(null); return; }
    const controller = new AbortController();
    api('/shifts?cashboxId=' + box.id, {signal: controller.signal, background: true})
      .then(list => setShift(Array.isArray(list) && list.some(s => s.status === 'open') ? 'open' : 'closed')).catch(() => setShift(null));
    return () => controller.abort();
  }, [box?.id, page]);
  const ThemeIcon = theme === 'light' ? Sun : theme === 'dark' ? Moon : Monitor;
  const group = groupOf[page];
  const [profileOpen, setProfileOpen] = useState(false);
  const avatarSrc = useAvatarSrc(user.id);
  useEffect(() => {
    const controller = new AbortController();
    api('/profile', {signal: controller.signal, background: true}).then(p => setAvatarVersion(user.id, p.avatar?.version)).catch(() => {});
    return () => controller.abort();
  }, [user.id]);
  return <header className="topbar fc-topbar">
    <button className="mobile-menu icon-btn" aria-label={t('Открыть меню')} title={t('Открыть меню')} aria-expanded={menuOpen} onClick={onMenu}><Menu size={20}/></button>
    <div className="fc-history" role="group" aria-label={t('История переходов')}>
      <button className="icon-btn" title={t('Назад')} aria-label={t('Назад')} onClick={() => window.history.back()}><ArrowLeft size={18}/></button>
      <button className="icon-btn" title={t('Вперёд')} aria-label={t('Вперёд')} onClick={() => window.history.forward()}><ArrowRight size={18}/></button>
    </div>
    <nav className="fc-breadcrumbs" aria-label={t('Путь к разделу')}><ol>
      <li><a href="#/overview" onClick={e => { e.preventDefault(); onGo('overview'); }}>{t('Главная')}</a></li>
      {group && page !== 'overview' && <li aria-hidden="true" className="fc-crumb-group">{group}</li>}
      {page !== 'overview' && <li><strong aria-current="page">{titles[page] || t('Страница не найдена')}</strong></li>}
    </ol></nav>
    <button type="button" className="fc-search" onClick={onSearch} aria-label={t('Поиск и команды')} title={t('Поиск и команды (Ctrl+K)')}>
      <Search size={17} aria-hidden="true"/><span>{t('Поиск и команды')}</span><kbd>Ctrl K</kbd>
    </button>
    {box && <div className="fc-context" title={t('Текущая касса и состояние смены')}>
      <Wallet size={16} aria-hidden="true"/><span><strong>{box.name}</strong>{box.branch && <small>{box.branch}</small>}</span>
      {shift && <span className={'fc-shift ' + shift}>{shift === 'open' ? t('Смена открыта') : t('Смена закрыта')}</span>}
    </div>}
    <Clock24/>
    <div className="fc-actions">
      {!erpOnly(user.roles) && <Notifications onGo={onGo}/>}
      <Dropdown className="fc-lang" title={t('Язык интерфейса')} label={<span className="fc-lang-code">{languages.find(l => l.code === language).short}</span>}>
        <div className="fc-menu-title">{t('Язык интерфейса')}</div>
        {languages.map(item => <button key={item.code} type="button" role="menuitemradio" aria-checked={item.code === language} lang={item.code} data-close onClick={() => switchLanguage(item.code)}>{item.label}</button>)}
      </Dropdown>
      <Dropdown className="fc-theme" title={t('Тема оформления')} icon={<ThemeIcon size={18} aria-hidden="true"/>}>
        <div className="fc-menu-title">{t('Тема оформления')}</div>
        {[['light', t('Светлая'), Sun], ['dark', t('Тёмная'), Moon], ['system', t('Как в системе'), Monitor]].map(([id, label, Icon]) =>
          <button key={id} type="button" role="menuitemradio" aria-checked={theme === id} data-close onClick={() => onTheme(id)}><Icon size={16} aria-hidden="true"/>{label}</button>)}
      </Dropdown>
      <Dropdown className="fc-profile" title={t('Профиль сотрудника')} label={<><Avatar name={user.fullName} src={avatarSrc} size={30}/><span className="fc-profile-name">{user.fullName}</span></>}>
        <div className="fc-profile-card"><Avatar name={user.fullName} src={avatarSrc} size={44}/><div><strong>{user.fullName}</strong><small>{rolesText(user.roles)}</small><small>{user.login}</small></div></div>
        <button type="button" role="menuitem" data-close onClick={() => setProfileOpen(true)}><UserRound size={16} aria-hidden="true"/>{t('Мой профиль')}</button>
        <button type="button" role="menuitem" data-close onClick={() => onGo('security')}><ShieldCheck size={16} aria-hidden="true"/>{t('Безопасность')}</button>
        {lockSupported && <button type="button" role="menuitem" data-close onClick={onLock}><LockKeyhole size={16} aria-hidden="true"/>{t('Заблокировать')}<kbd>Ctrl Shift L</kbd></button>}
        <button type="button" role="menuitem" data-close disabled={busy} onClick={onLogout}><LogOut size={16} aria-hidden="true"/>{t('Выйти из системы')}</button>
      </Dropdown>
    </div>
    {profileOpen && <ProfileDialog user={user} onClose={() => setProfileOpen(false)}/>}
  </header>;
}

// Экран блокировки: финансовая часть приложения размонтирована, поэтому суммы не остаются в DOM.
export function LockScreen({user, box, lockedAt, onUnlock, onLogout}) {
  const lockAvatar = useAvatarSrc(user.id);
  const [error, setError] = useState(''), [busy, setBusy] = useState(false);
  const submit = async event => {
    event.preventDefault();
    if (busy) return;
    const password = new FormData(event.currentTarget).get('password');
    setBusy(true); setError('');
    try { await onUnlock(password); }
    catch (failure) { setError(failure.message); event.target.reset?.(); }
    finally { setBusy(false); }
  };
  return <main className="fc-lock" aria-labelledby="lock-title">
    <section className="fc-lock-card">
      <div className="fc-lock-head"><Brand/><span className="fc-lock-badge"><LockKeyhole size={13} aria-hidden="true"/>{t('Заблокировано')}</span></div>
      <div className="fc-lock-who">
        <Avatar name={user.fullName} src={lockAvatar} size={52}/>
        <div><strong>{user.fullName}</strong><span>{rolesText(user.roles)}</span></div>
      </div>
      <h1 id="lock-title">{t('Рабочее место заблокировано')}</h1>
      <p className="fc-lock-meta">
        {box && <span><Landmark size={14} aria-hidden="true"/>{box.name}</span>}
        <span><Clock size={14} aria-hidden="true"/>{dateTimeText(lockedAt)}</span>
      </p>
      <p className="fc-lock-note"><ShieldCheck size={16} aria-hidden="true"/>{t('Кассовая смена не закрывается. Финансовые данные скрыты до подтверждения личности.')}</p>
      <form onSubmit={submit}>
        <label className="field"><span>{t('Пароль')}</span><PasswordInput name="password" required maxLength={256} autoComplete="current-password" autoFocus/></label>
        {error && <p className="error" role="alert">{error}</p>}
        <button className="button primary wide" disabled={busy}>{busy ? t('Проверка…') : t('Разблокировать')}<KeyRound size={18} aria-hidden="true"/></button>
      </form>
      <button type="button" className="auth-link" onClick={onLogout}>{t('Выйти и войти под другим сотрудником')}</button>
    </section>
  </main>;
}

// Командное меню Ctrl+K: переход к разделам и частые действия. Ищет только по разделам, доступным роли.
// Серверный поиск: задержка 250 мс, устаревший запрос отменяется, сервер сам ограничивает выдачу доступными кассами.
function useServerSearch(query) {
  const [state, setState] = useState({status: 'idle', data: null});
  useEffect(() => {
    const q = query.trim();
    if (q.length < 2) { setState({status: 'idle', data: null}); return; }
    const controller = new AbortController();
    setState(s => ({...s, status: 'loading'}));
    const timer = setTimeout(() => {
      api('/search?' + new URLSearchParams({q: q.slice(0, 100), limit: 5}), {signal: controller.signal})
        .then(data => setState({status: 'success', data}))
        .catch(error => { if (error.name !== 'AbortError') setState({status: error.status === 404 ? 'unsupported' : 'error', data: null}); });
    }, 250);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [query]);
  return state;
}

export function CommandPalette({user, onClose, onGo, actions, onDocument}) {
  const [query, setQuery] = useState(''), [index, setIndex] = useState(0);
  const input = useRef(null);
  const search = useServerSearch(query);
  const items = useMemo(() => {
    const pages = navigation.flatMap(group => group.items.filter(([id]) => canSee(id, user.roles)).map(([id, label, Icon]) => ({id: 'page:' + id, label, hint: group.label, Icon, run: () => onGo(id)})));
    const all = [...actions, ...pages];
    const q = query.trim().toLocaleLowerCase();
    const local = q ? all.filter(item => (item.label + ' ' + item.hint).toLocaleLowerCase().includes(q)) : all;
    const d = search.data || {};
    const found = [
      ...(d.operations || []).map(o => ({id: 'op:' + o.id, label: (o.documentNumber || '№' + o.id) + ' · ' + money(o.amount) + ' TJS', hint: o.description || t('Документ'), Icon: ReceiptText, run: () => onDocument?.(o)})),
      ...(d.transfers || []).map(x => ({id: 'tr:' + x.id, label: x.number || t('Перевод') + ' №' + x.id, hint: t('Переводы'), Icon: ArrowLeftRight, run: () => onGo('transfers')})),
      ...(d.shifts || []).map(x => ({id: 'sh:' + x.id, label: x.number || t('Смена') + ' №' + x.id, hint: t('Кассовые смены'), Icon: Clock, run: () => onGo('shifts', {box: String(x.cashboxId || '')})})),
      ...(d.cashboxes || []).map(x => ({id: 'cb:' + x.id, label: x.name, hint: t('Кассы'), Icon: Wallet, run: () => onGo('operations', {box: String(x.id)})})),
      ...(d.counterparties || []).map(x => ({id: 'cp:' + x.id, label: x.name, hint: t('Контрагенты'), Icon: Handshake, run: () => onGo('counterparties', {q: x.name})})),
      ...(d.users || []).map(x => ({id: 'us:' + x.id, label: x.fullName, hint: t('Сотрудники'), Icon: UsersRound, run: () => onGo('users', {q: x.login || x.fullName})}))
    ];
    return [...local, ...found];
  }, [query, user.roles, actions, onGo, search.data, onDocument]);
  useEffect(() => { input.current?.focus(); }, []);
  useEffect(() => { setIndex(0); }, [query]);
  const choose = item => { onClose(); item?.run(); };
  const key = e => {
    if (e.key === 'Escape') { e.preventDefault(); onClose(); }
    if (e.key === 'ArrowDown') { e.preventDefault(); setIndex(i => Math.min(items.length - 1, i + 1)); }
    if (e.key === 'ArrowUp') { e.preventDefault(); setIndex(i => Math.max(0, i - 1)); }
    if (e.key === 'Enter') { e.preventDefault(); choose(items[index]); }
  };
  return <div className="modal-backdrop fc-palette-backdrop" onClick={e => e.target === e.currentTarget && onClose()}>
    <section className="fc-palette" role="dialog" aria-modal="true" aria-label={t('Поиск и команды')} onKeyDown={key}>
      <div className="fc-palette-input"><Search size={18} aria-hidden="true"/>
        <input ref={input} value={query} onChange={e => setQuery(e.target.value)} placeholder={t('Раздел или действие…')} aria-label={t('Раздел или действие')}
          role="combobox" aria-expanded="true" aria-controls="palette-list" aria-activedescendant={items[index] ? 'cmd-' + index : undefined}/>
        <kbd>Esc</kbd></div>
      <ul id="palette-list" role="listbox" className="fc-palette-list">
        {items.map((item, i) => <li key={item.id} id={'cmd-' + i} role="option" aria-selected={i === index} className={i === index ? 'active' : ''}
          onMouseEnter={() => setIndex(i)} onClick={() => choose(item)}><item.Icon size={17} aria-hidden="true"/><span>{item.label}</span><small>{item.hint}</small>{i === index && <CornerDownLeft size={15} aria-hidden="true"/>}</li>)}
        {search.status === 'loading' && <li className="fc-palette-empty" role="status">{t('Поиск в документах…')}</li>}
        {search.status === 'unsupported' && query.trim().length >= 2 && <li className="fc-palette-empty">{t('Поиск по документам на этом сервере недоступен.')}</li>}
        {search.status === 'error' && <li className="fc-palette-empty">{t('Не удалось выполнить поиск.')}</li>}
        {!items.length && search.status !== 'loading' && <li className="fc-palette-empty">{t('Ничего не найдено')}</li>}
      </ul>
    </section>
  </div>;
}

export function StatusPage({code, onHome, onBack}) {
  const forbidden = code === 403;
  const Icon = forbidden ? ShieldAlert : SearchX;
  return <section className="panel fc-status-page" role={forbidden ? 'alert' : undefined}>
    <span className="fc-status-icon" aria-hidden="true"><Icon size={30}/></span>
    <p className="fc-status-code">{code}</p>
    <h2>{forbidden ? t('Раздел недоступен для вашей роли') : t('Страница не найдена')}</h2>
    <p>{forbidden ? t('Если доступ нужен для работы, обратитесь к администратору.') : t('Адрес устарел или введён с ошибкой. Вернитесь на главную или к предыдущей странице.')}</p>
    <div className="row-actions"><button className="button primary" onClick={onHome}>{t('На главную')}</button><button className="button secondary" onClick={onBack}><ArrowLeft size={17} aria-hidden="true"/>{t('Назад')}</button></div>
  </section>;
}

