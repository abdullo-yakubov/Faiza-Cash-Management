import React, {useState} from 'react';
import qrcode from 'qrcode-generator';
import {api, setToken} from '../services/api.js';
import {Brand, Field} from '../components/ui';
import {PasswordInput} from '../components/PasswordInput';
import {t} from '../i18n/index.js';

// QR рисуется в браузере: секрет не передаётся сторонним сервисам.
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

export function TwoFactorPanel({enabled, onDone}) {
  const [setup, setSetup] = useState(null);
  const [codes, setCodes] = useState(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  const submit = action => async event => {
    event.preventDefault();
    if (busy) return;
    const body = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError('');
    try {
      await action(body);
    } catch (failure) {
      setError(failure.message);
    } finally {
      setBusy(false);
    }
  };
  const begin = submit(async body => setSetup(await api('/auth/2fa/setup', {method: 'POST', body})));
  const confirm = submit(async body => {
    const result = await api('/auth/2fa/enable', {method: 'POST', body});
    setToken(result.session.accessToken);
    setCodes(result.recoveryCodes);
  });
  const disable = submit(async body => {
    const result = await api('/auth/2fa/disable', {method: 'POST', body});
    setToken(result.session.accessToken);
    onDone(result.session);
  });
  const failure = error && <p className="error" role="alert">{error}</p>;

  if (codes) return <div>
    <p className="warning">{t('Сохраните резервные коды. Они показываются один раз, каждый код действует однократно.')}</p>
    <ul className="recovery-codes">{codes.map(code => <li key={code}><code>{code}</code></li>)}</ul>
    <button className="button primary" type="button" onClick={() => onDone(null)}>{t('Коды сохранены')}</button>
  </div>;

  if (enabled) return <form onSubmit={disable}>
    <p className="muted">{t('Двухфакторный вход включён. Для отключения укажите пароль и код.')}</p>
    <Field label={t('Текущий пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
    <Field label={t('Код из приложения или резервный код')}><input name="code" required maxLength={32} autoComplete="one-time-code"/></Field>
    {failure}
    <button className="button danger" disabled={busy}>{t('Отключить двухфакторный вход')}</button>
  </form>;

  if (setup) return <form key="code" onSubmit={confirm}>
    <p>{t('Отсканируйте QR-код в приложении-аутентификаторе и введите полученный код.')}</p>
    <QrCode value={setup.uri}/>
    <p className="field-hint">{t('Ключ для ручного ввода:')} <code className="totp-secret">{setup.secret}</code></p>
    <Field label={t('Код из приложения')}><input name="code" required inputMode="numeric" pattern="[0-9 ]{6,7}" maxLength={7} autoComplete="one-time-code" autoFocus/></Field>
    {failure}
    <button className="button primary" disabled={busy}>{t('Включить двухфакторный вход')}</button>
  </form>;

  return <form key="password" onSubmit={begin}>
    <p className="muted">{t('При входе потребуется пароль и код из приложения на телефоне.')}</p>
    <Field label={t('Текущий пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
    {failure}
    <button className="button primary" disabled={busy}>{t('Настроить двухфакторный вход')}</button>
  </form>;
}

export function TwoFactorRequired({onDone, onLogout}) {
  return <div className="splash"><section className="panel settings-panel"><Brand/>
    <h2>{t('Включите двухфакторный вход')}</h2>
    <p>{t('Для вашей роли он обязателен.')}</p>
    <TwoFactorPanel enabled={false} onDone={onDone}/>
    <button className="auth-link" type="button" onClick={onLogout}>{t('Выйти из системы')}</button>
  </section></div>;
}
