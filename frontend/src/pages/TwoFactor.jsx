import React, {useState} from 'react';
import qrcode from 'qrcode-generator';
import {Copy, Check, Printer, Download, Smartphone, ScanLine} from '../components/icons.jsx';
import {api, setToken} from '../services/api.js';
import {Field} from '../components/ui';
import {PasswordInput} from '../components/PasswordInput';
import {OtpInput} from '../components/OtpInput.jsx';
import {t} from '../i18n/index.js';

// QR рисуется в браузере из otpauth-URI, полученного от сервера: секрет не уходит сторонним сервисам
// и нигде не сохраняется (ни storage, ни консоль) — только в состоянии компонента до закрытия окна.
function QrCode({value}) {
  const qr = qrcode(0, 'M');
  qr.addData(value);
  qr.make();
  const size = qr.getModuleCount();
  let path = '';
  for (let y = 0; y < size; y++)
    for (let x = 0; x < size; x++)
      if (qr.isDark(y, x)) path += `M${x + 4} ${y + 4}h1v1h-1z`;
  return <svg className="qr-code" role="img" aria-label={t('QR-код для приложения')} viewBox={`0 0 ${size + 8} ${size + 8}`} shapeRendering="crispEdges">
    <rect width="100%" height="100%" fill="#fff"/><path d={path} fill="#000"/>
  </svg>;
}

function CopyButton({text, label}) {
  const [done, setDone] = useState(false);
  return <button type="button" className="button secondary small" onClick={async () => {
    try { await navigator.clipboard.writeText(text); setDone(true); setTimeout(() => setDone(false), 1800); } catch { /* clipboard unavailable: value stays visible */ }
  }}>{done ? <Check size={16} aria-hidden="true"/> : <Copy size={16} aria-hidden="true"/>}{done ? t('Скопировано') : label}</button>;
}

export function RecoveryCodes({codes, onDone}) {
  const text = codes.join('\n');
  const download = () => {
    const url = URL.createObjectURL(new Blob([t('Резервные коды Faiza Cash. Каждый код действует один раз.') + '\n\n' + text + '\n'], {type: 'text/plain;charset=utf-8'}));
    const a = document.createElement('a'); a.href = url; a.download = 'faiza-cash-recovery-codes.txt'; a.click(); setTimeout(() => URL.revokeObjectURL(url), 1000);
  };
  return <div className="recovery-block">
    <p className="warning">{t('Сохраните резервные коды. Они показываются один раз, каждый код действует однократно. Храните их отдельно от телефона.')}</p>
    <ul className="recovery-codes">{codes.map(code => <li key={code}><code>{code}</code></li>)}</ul>
    <div className="row-actions">
      <CopyButton text={text} label={t('Копировать')}/>
      <button type="button" className="button secondary small" onClick={download}><Download size={16} aria-hidden="true"/>{t('Скачать')}</button>
      <button type="button" className="button secondary small" onClick={() => window.print()}><Printer size={16} aria-hidden="true"/>{t('Печать')}</button>
    </div>
    <button className="button primary" type="button" onClick={onDone}>{t('Коды сохранены')}</button>
  </div>;
}

export function TwoFactorPanel({enabled, onDone}) {
  const [setup, setSetup] = useState(null);
  const [codes, setCodes] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const [mode, setMode] = useState('status');

  const submit = action => async event => {
    event.preventDefault();
    if (busy) return;
    const body = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true); setError('');
    try { await action(body); }
    catch (failure) { setError(failure.message); if (failure.code === 'two_factor_invalid') setAttempt(a => a + 1); }
    finally { setBusy(false); }
  };
  const begin = submit(async body => setSetup(await api('/auth/2fa/setup', {method: 'POST', body})));
  const confirm = submit(async body => {
    if (!/^\d{6}$/.test(body.code || '')) throw new Error(t('Введите шесть цифр из приложения.'));
    const result = await api('/auth/2fa/enable', {method: 'POST', body});
    setToken(result.session.accessToken);
    setSetup(null);
    setCodes(result.recoveryCodes);
  });
  const regenerate = submit(async body => { const result = await api('/auth/2fa/recovery-codes', {method: 'POST', body}); setCodes(result.recoveryCodes || result.codes || []); });
  const disable = submit(async body => {
    const result = await api('/auth/2fa/disable', {method: 'POST', body});
    setToken(result.session.accessToken);
    onDone(result.session);
  });
  const failure = error && <p className="error" role="alert">{error}</p>;

  if (codes) return <RecoveryCodes codes={codes} onDone={() => { setCodes(null); setMode('status'); onDone(null); }}/>;

  if (enabled && mode === 'codes') return <form onSubmit={regenerate}>
    <p className="muted">{t('Новые резервные коды заменят прежние: старые перестанут действовать.')}</p>
    <Field label={t('Текущий пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
    <OtpInput key={attempt} invalid={Boolean(error)}/>
    {failure}
    <div className="row-actions"><button className="button primary" disabled={busy}>{t('Выпустить новые коды')}</button><button type="button" className="button secondary" onClick={() => { setMode('status'); setError(''); }}>{t('Отмена')}</button></div>
  </form>;

  if (enabled) return <form onSubmit={disable}>
    <p className="muted">{t('Двухфакторный вход включён. Для отключения укажите пароль и код из приложения или резервный код.')}</p>
    <Field label={t('Текущий пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
    <Field label={t('Код из приложения или резервный код')}><input name="code" required maxLength={32} autoComplete="one-time-code" autoCapitalize="none" spellCheck={false}/></Field>
    {failure}
    <div className="row-actions"><button className="button danger" disabled={busy}>{t('Отключить двухфакторный вход')}</button>
      <button type="button" className="button secondary" onClick={() => { setMode('codes'); setError(''); }}>{t('Новые резервные коды')}</button></div>
  </form>;

  if (setup) return <form key="code" onSubmit={confirm} className="twofactor-setup">
    <ol className="setup-steps">
      <li><Smartphone size={18} aria-hidden="true"/><span>{t('Установите Google Authenticator, Microsoft Authenticator или другое TOTP-приложение.')}</span></li>
      <li><ScanLine size={18} aria-hidden="true"/><span>{t('Отсканируйте QR-код в приложении.')}</span></li>
    </ol>
    <QrCode value={setup.uri}/>
    <details className="manual-key"><summary>{t('Не удаётся отсканировать? Ввести ключ вручную')}</summary>
      <p className="field-hint">{t('Тип: по времени (TOTP), 6 цифр, 30 секунд.')}</p>
      <p><code className="totp-secret">{setup.secret}</code></p>
      <CopyButton text={setup.secret} label={t('Копировать ключ')}/>
    </details>
    <OtpInput key={attempt} autoFocus invalid={Boolean(error)} label={t('Введите код из приложения')}/>
    {failure}
    <button className="button primary" disabled={busy}>{busy ? t('Проверка…') : t('Включить двухфакторный вход')}</button>
  </form>;

  return <form key="password" onSubmit={begin}>
    <p className="muted">{t('При входе потребуется пароль и шестизначный код из приложения на телефоне.')}</p>
    <Field label={t('Текущий пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
    {failure}
    <button className="button primary" disabled={busy}>{t('Настроить двухфакторный вход')}</button>
  </form>;
}

export function TwoFactorRequired({onDone, onLogout}) {
  return <div className="splash"><section className="panel settings-panel">
    <h2>{t('Включите двухфакторный вход')}</h2>
    <p>{t('Для вашей роли он обязателен. До завершения настройки рабочие разделы недоступны.')}</p>
    <TwoFactorPanel enabled={false} onDone={onDone}/>
    <button className="auth-link" type="button" onClick={onLogout}>{t('Выйти из системы')}</button>
  </section></div>;
}
