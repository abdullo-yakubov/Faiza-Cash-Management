import React, {useCallback, useEffect, useState} from 'react';
import {ShieldCheck, ShieldAlert, KeyRound, MonitorSmartphone, LockKeyhole, History, LifeBuoy, LogOut} from '../components/icons.jsx';
import {api} from '../services/api.js';
import {TwoFactorPanel} from './TwoFactor.jsx';
import {PasswordForm} from './Login.jsx';
import {Loading} from '../components/PageParts.jsx';
import {dateTimeText} from '../utils/format.js';
import {t} from '../i18n/index.js';
import {StatusBadge} from '../components/StatusBadge.jsx';

const historyLabels = {
  login: t('Вход'), login_failed: t('Неудачный вход'), logout: t('Выход'), login_new_device: t('Вход с нового устройства'), two_factor_failed: t('Неверный код 2FA'),
  session_locked: t('Блокировка рабочего места'), session_unlocked: t('Разблокировка'), session_unlock_failed: t('Неудачная разблокировка'), password_changed: t('Смена пароля'),
  password_recovered: t('Восстановление пароля'), refresh_token_reuse: t('Повторное использование сеанса'), login_blocked: t('Вход ограничен'), two_factor_reset: t('Сброс 2FA'),
  two_factor_disabled: t('Отключение 2FA'), access_denied: t('Отказ в доступе'), approval_self_denied: t('Попытка согласовать свой документ'),
  user_password_reset_link: t('Ссылка сброса пароля'), user_sessions_revoked: t('Завершение сеансов сотрудника')
};
const alarming = new Set(['login_failed', 'two_factor_failed', 'session_unlock_failed', 'refresh_token_reuse', 'login_new_device', 'login_blocked', 'access_denied', 'approval_self_denied']);

// Браузер и система из User-Agent — только для подписи, без точной версии.
export function deviceName(agent = '') {
  const browser = /Edg\//.test(agent) ? 'Edge' : /OPR\//.test(agent) ? 'Opera' : /Firefox\//.test(agent) ? 'Firefox' : /Chrome\//.test(agent) ? 'Chrome' : /Safari\//.test(agent) ? 'Safari' : t('Браузер');
  const system = /Windows/.test(agent) ? 'Windows' : /Android/.test(agent) ? 'Android' : /iPhone|iPad/.test(agent) ? 'iOS' : /Mac OS/.test(agent) ? 'macOS' : /Linux/.test(agent) ? 'Linux' : '';
  return system ? browser + ' · ' + system : browser;
}

function useLoad(path, deps = []) {
  const [state, setState] = useState({status: 'loading'});
  const load = useCallback(() => {
    const controller = new AbortController();
    setState(s => ({...s, status: s.data ? 'refreshing' : 'loading'}));
    api(path, {signal: controller.signal}).then(data => setState({status: 'success', data}))
      .catch(error => { if (error.name !== 'AbortError') setState({status: error.status === 404 ? 'unsupported' : 'error', error}); });
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);
  useEffect(load, [load]);
  return [state, load];
}

function Section({icon: Icon, title, hint, children, actions}) {
  return <section className="panel sec-section"><div className="panel-heading"><div className="sec-title"><span className="sec-icon" aria-hidden="true"><Icon size={18}/></span><div><h2>{title}</h2>{hint && <p>{hint}</p>}</div></div>{actions}</div><div className="sec-body">{children}</div></section>;
}

function Unavailable({state}) {
  if (state.status === 'unsupported') return <p className="muted">{t('Сервер пока не поддерживает эту функцию.')}</p>;
  return <p className="error" role="alert">{state.error?.message}</p>;
}

export function SecurityPage({user, onUser, onNotice, onSignedOut, admin, auditor}) {
  const [twoFactor, reloadTwoFactor] = useLoad('/auth/2fa');
  const [sessions, reloadSessions] = useLoad('/auth/sessions');
  const [history] = useLoad('/auth/login-history?limit=20');
  const [session] = useLoad('/auth/session');
  const [busy, setBusy] = useState(false), [error, setError] = useState('');
  const run = async (action, message) => {
    if (busy) return;
    setBusy(true); setError('');
    try { await action(); if (message) onNotice(message); } catch (failure) { setError(failure.message); } finally { setBusy(false); }
  };
  const enabled = twoFactor.status === 'success' ? twoFactor.data.enabled : user.twoFactorEnabled;
  const others = sessions.status === 'success' ? sessions.data.filter(s => !s.current) : [];

  return <div className="sec-page">
    <div className="sec-summary" role="list">
      <div role="listitem" className={'sec-card ' + (enabled ? 'good' : 'warn')}>{enabled ? <ShieldCheck size={20} aria-hidden="true"/> : <ShieldAlert size={20} aria-hidden="true"/>}
        <span>{t('Двухфакторный вход')}</span><strong>{enabled ? t('Включён') : t('Выключен')}</strong></div>
      <div role="listitem" className="sec-card"><LifeBuoy size={20} aria-hidden="true"/><span>{t('Резервных кодов осталось')}</span><strong>{twoFactor.status === 'success' && enabled ? twoFactor.data.recoveryCodesLeft : '—'}</strong></div>
      <div role="listitem" className="sec-card"><MonitorSmartphone size={20} aria-hidden="true"/><span>{t('Активных сеансов')}</span><strong>{sessions.status === 'success' ? sessions.data.length : '—'}</strong></div>
      <div role="listitem" className="sec-card"><LockKeyhole size={20} aria-hidden="true"/><span>{t('Автоблокировка')}</span><strong>{session.status === 'success' ? Math.round(session.data.idleLockSeconds / 60) + ' ' + t('мин') : '—'}</strong></div>
    </div>
    {error && <p className="error" role="alert">{error}</p>}

    <div className="sec-grid">
      <Section icon={ShieldCheck} title={t('Двухфакторный вход')} hint={t('Код из Google Authenticator, Microsoft Authenticator или другого TOTP-приложения.')}>
        {twoFactor.status === 'loading' ? <Loading/> : <TwoFactorPanel key={String(enabled)} enabled={enabled} onDone={next => {
          if (next) onUser({...next.user, twoFactorSetupRequired: next.twoFactorSetupRequired}); else onUser({...user, twoFactorEnabled: true});
          reloadTwoFactor(); onNotice(next ? t('Двухфакторный вход отключён.') : t('Настройки двухфакторного входа сохранены.'));
        }}/>}
      </Section>
      <Section icon={KeyRound} title={t('Пароль')} hint={t('Минимум 10 символов, буквы и цифры. Не используйте пароль от других систем.')}>
        <PasswordForm onDone={() => { reloadSessions(); onNotice(t('Пароль изменён. Остальные сеансы завершены.')); }}/>
      </Section>
    </div>

    <Section icon={MonitorSmartphone} title={t('Активные сеансы')} hint={t('Устройства, где выполнен вход в вашу учётную запись.')}
      actions={others.length > 0 && <button className="button secondary" disabled={busy} onClick={() => run(async () => { await api('/auth/sessions/revoke-others', {method: 'POST'}); reloadSessions(); }, t('Остальные сеансы завершены.'))}><LogOut size={16} aria-hidden="true"/>{t('Завершить все, кроме текущего')}</button>}>
      {sessions.status === 'loading' ? <Loading/> : sessions.status !== 'success' && sessions.status !== 'refreshing' ? <Unavailable state={sessions}/> :
        <div className="table-scroll"><table className="compact-table"><thead><tr><th>{t('Устройство')}</th><th>{t('IP-адрес')}</th><th>{t('Вход')}</th><th>{t('Последняя активность')}</th><th>{t('Состояние')}</th><th><span className="sr-only">{t('Действия')}</span></th></tr></thead>
          <tbody>{sessions.data.map(s => <tr key={s.id}>
            <td><strong>{deviceName(s.userAgent)}</strong>{s.current && <small className="sec-current">{t('Текущее устройство')}</small>}</td>
            <td>{s.ipAddress || '—'}</td><td>{dateTimeText(s.createdAt)}</td><td>{dateTimeText(s.lastActivityAt)}</td>
            <td><StatusBadge status={s.locked ? 'blocked' : 'active'}/></td>
            <td className="numeric">{!s.current && <button className="text-btn" disabled={busy} onClick={() => run(async () => { await api('/auth/sessions/' + s.id, {method: 'DELETE'}); reloadSessions(); }, t('Сеанс завершён.'))}>{t('Завершить')}</button>}</td>
          </tr>)}</tbody></table></div>}
    </Section>

    <Section icon={History} title={t('История входов и действий безопасности')} hint={t('Последние 20 событий вашей учётной записи.')}>
      {history.status === 'loading' ? <Loading/> : history.status !== 'success' ? <Unavailable state={history}/> : !history.data.length ? <p className="muted">{t('Событий пока нет.')}</p> :
        <ol className="sec-timeline">{history.data.map(e => <li key={e.id} className={alarming.has(e.action) ? 'alarm' : ''}>
          <time>{dateTimeText(e.timestampUtc)}</time><strong>{historyLabels[e.action] || e.action}</strong>
          <span>{[deviceName(e.userAgent), e.ipAddress].filter(Boolean).join(' · ')}</span></li>)}</ol>}
    </Section>

    {(admin || auditor) && <OrganizationSecurity admin={admin} onNotice={onNotice}/>}
  </div>;
}

function OrganizationSecurity({admin, onNotice}) {
  const [settings, reload] = useLoad('/settings/security');
  const [overview] = useLoad('/security/overview');
  const [busy, setBusy] = useState(false), [error, setError] = useState('');
  const save = async event => {
    event.preventDefault();
    if (busy) return;
    const form = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true); setError('');
    try { await api('/settings/security', {method: 'PUT', body: {idleLockMinutes: Number(form.idleLockMinutes), sessionAbsoluteHours: Number(form.sessionAbsoluteHours)}}); reload(); onNotice(t('Параметры безопасности сохранены.')); }
    catch (failure) { setError(failure.message); } finally { setBusy(false); }
  };
  return <Section icon={ShieldAlert} title={t('Безопасность организации')} hint={t('Сводка за последние 24 часа и параметры сеансов.')}>
    {overview.status === 'success' && <div className="sec-summary compact">
      <div className="sec-card"><span>{t('Активных сеансов')}</span><strong>{overview.data.activeSessions}</strong></div>
      <div className="sec-card"><span>{t('Неудачных входов')}</span><strong>{overview.data.failedLoginsLast24h}</strong></div>
      <div className="sec-card"><span>{t('Отказов в доступе')}</span><strong>{overview.data.deniedLast24h}</strong></div>
      <div className={'sec-card ' + (overview.data.usersWithoutTwoFactor.length ? 'warn' : 'good')}><span>{t('Без двухфакторного входа')}</span><strong>{overview.data.usersWithoutTwoFactor.length}</strong></div>
    </div>}
    {overview.status === 'success' && overview.data.recent.length > 0 && <ol className="sec-timeline">{overview.data.recent.slice(0, 8).map(e => <li key={e.id} className={alarming.has(e.action) ? 'alarm' : ''}>
      <time>{dateTimeText(e.timestampUtc)}</time><strong>{historyLabels[e.action] || e.action}</strong><span>{e.ipAddress || ''}</span></li>)}</ol>}
    {(overview.status === 'error' || overview.status === 'unsupported') && <Unavailable state={overview}/>}
    {settings.status === 'success' && <form className="sec-settings" onSubmit={save}>
      <label className="field"><span>{t('Автоблокировка после простоя, минут (1–60)')}</span><input name="idleLockMinutes" type="number" min={1} max={60} required defaultValue={settings.data.idleLockMinutes} disabled={!admin}/></label>
      <label className="field"><span>{t('Максимальная длительность сеанса, часов (1–24)')}</span><input name="sessionAbsoluteHours" type="number" min={1} max={24} required defaultValue={settings.data.sessionAbsoluteHours} disabled={!admin}/></label>
      {error && <p className="error" role="alert">{error}</p>}
      {admin ? <button className="button primary" disabled={busy}>{t('Сохранить параметры')}</button> : <p className="muted">{t('Параметры изменяет администратор.')}</p>}
    </form>}
  </Section>;
}
