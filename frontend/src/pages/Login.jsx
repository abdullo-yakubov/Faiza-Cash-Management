import React, {useEffect, useRef, useState} from 'react';
import {ArrowRight, ArrowLeft, KeyRound, Mail, MailCheck, ShieldCheck, Smartphone, LifeBuoy, CircleX, Check, ShieldQuestion} from 'lucide-react';
import {api, setToken} from '../services/api';
import {sessionUser} from '../services/contracts.js';
import {Brand, Field, APP_VERSION} from '../components/ui';
import {PasswordInput} from '../components/PasswordInput';
import {OtpInput} from '../components/OtpInput.jsx';
import {t, language, languages, switchLanguage} from '../i18n/index.js';
import architectureImage from '../assets/photos/distribution-architecture.webp';

function LanguageSwitch() {
  return <div className="auth-languages" role="group" aria-label={t('Язык интерфейса')}>
    {languages.map(item => <button key={item.code} type="button" lang={item.code} aria-pressed={item.code === language} onClick={() => switchLanguage(item.code)}>{item.short}</button>)}
  </div>;
}

// Требования к паролю совпадают с серверными (Password.Valid): 10–256 символов, буквы и цифры.
export function passwordChecks(value = '', confirm) {
  const checks = [
    [t('От 10 до 256 символов'), value.length >= 10 && value.length <= 256],
    [t('Есть буквы'), /\p{L}/u.test(value)],
    [t('Есть цифры'), /\d/.test(value)]
  ];
  if (confirm !== undefined) checks.push([t('Пароли совпадают'), value.length > 0 && value === confirm]);
  return checks;
}

function PasswordRules({value, confirm}) {
  return <ul className="password-rules" aria-label={t('Требования к паролю')}>
    {passwordChecks(value, confirm).map(([label, ok]) => <li key={label} className={ok ? 'ok' : ''}>
      {ok ? <Check size={14} aria-hidden="true"/> : <span className="rule-dot" aria-hidden="true"/>}{label}<span className="sr-only">{ok ? t('выполнено') : t('не выполнено')}</span></li>)}
  </ul>;
}

function AuthFrame({icon: Icon, title, hint, children}) {
  return <main className="login-layout">
    <aside className="login-story" aria-hidden="true"><img className="login-photo" src={architectureImage} alt="" fetchPriority="high"/><Brand tone="onDark"/>
      <div className="story-content">
        <h1>{t('Управление')}<br/><span>{t('дистрибуцией')}</span></h1>
        <p>{t('Финансы, склад, закупки и аналитика филиалов в Душанбе, Худжанде и Бохтаре в одной системе')}</p>
        <ul className="story-points">
          <li><ShieldCheck size={18}/>{t('Двухфакторный вход и журнал действий')}</li>
          <li><KeyRound size={18}/>{t('Каждая операция проводится по документу')}</li>
        </ul>
      </div>
      <small>v{APP_VERSION} · {t('Независимый дипломный проект. Не является официальной системой компании.')}</small>
    </aside>
    <section className="login-form"><div className="login-box">
      <div className="login-top"><span className="login-brand-mobile"><Brand/></span><LanguageSwitch/></div>
      <span className="login-lock" aria-hidden="true"><Icon size={24}/></span>
      <h2 id="auth-title">{title}</h2>{hint && <p>{hint}</p>}
      {children}
    </div></section>
  </main>;
}

export function Login({onLogin, resetToken, onExitReset}) {
  if (resetToken != null) return <ResetPassword token={resetToken} onExit={onExitReset}/>;
  return <SignIn onLogin={onLogin}/>;
}

function SignIn({onLogin}) {
  const [mode, setMode] = useState('login');
  const [error, setError] = useState(() => window.location.hash === '#apple-error' ? t('Не удалось войти с Apple. Проверьте привязку Apple ID у администратора или войдите по email.') : '');
  const [busy, setBusy] = useState(false);
  const [appleEnabled, setAppleEnabled] = useState(false);
  const [codeKind, setCodeKind] = useState('totp');
  const [attempt, setAttempt] = useState(0);
  // Логин и пароль между шагами хранятся только в памяти компонента, не в storage.
  const credentials = useRef(null);
  useEffect(() => {
    if (mode !== 'login') return;
    const controller = new AbortController();
    api('/auth/apple/status', {signal: controller.signal}).then(r => setAppleEnabled(r.enabled === true)).catch(() => {});
    return () => controller.abort();
  }, [mode]);
  const go = next => { setError(''); setMode(next); };

  async function signIn(body) {
    const data = await api('/auth/login', {method: 'POST', body});
    credentials.current = null;
    setToken(data.accessToken);
    onLogin(sessionUser(data));
  }
  async function submit(event) {
    event.preventDefault();
    if (busy) return;
    const form = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true); setError('');
    try {
      if (mode === 'login') {
        credentials.current = {login: form.login, password: form.password};
        await signIn(credentials.current);
      } else {
        const code = String(form.code || '').trim();
        if (codeKind === 'totp' && !/^\d{6}$/.test(code)) throw new Error(t('Введите шесть цифр из приложения.'));
        await signIn({...credentials.current, code});
      }
    } catch (failure) {
      if (failure.code === 'two_factor_required') { setMode('code'); setCodeKind('totp'); }
      else { setError(failure.message); if (mode === 'code') setAttempt(a => a + 1); }
    } finally { setBusy(false); }
  }

  if (mode === 'forgot' || mode === 'sent') return <Forgot sent={mode === 'sent'} onSent={() => go('sent')} onBack={() => go('login')}/>;

  if (mode === 'code') return <AuthFrame icon={codeKind === 'totp' ? Smartphone : LifeBuoy}
    title={codeKind === 'totp' ? t('Подтвердите вход') : t('Вход по резервному коду')}
    hint={codeKind === 'totp' ? t('Пароль принят. Откройте приложение-аутентификатор и введите шестизначный код для Faiza Cash.') : t('Введите один из резервных кодов, сохранённых при включении двухфакторного входа. Каждый код действует один раз.')}>
    <form key={codeKind + attempt} onSubmit={submit} aria-labelledby="auth-title">
      {codeKind === 'totp'
        ? <OtpInput autoFocus invalid={Boolean(error)} onComplete={() => {}}/>
        : <Field label={t('Резервный код')}><input name="code" required maxLength={32} autoComplete="one-time-code" autoCapitalize="none" spellCheck={false} autoFocus/></Field>}
      {error && <p className="error" role="alert">{error}</p>}
      <button className="button primary wide" disabled={busy}>{busy ? t('Проверка…') : t('Подтвердить')}<ArrowRight size={18} aria-hidden="true"/></button>
    </form>
    <div className="auth-links">
      <button className="auth-link" type="button" onClick={() => { setError(''); setCodeKind(k => k === 'totp' ? 'recovery' : 'totp'); }}>
        {codeKind === 'totp' ? t('Нет доступа к телефону? Войти по резервному коду') : t('Ввести код из приложения')}</button>
      <button className="auth-link" type="button" onClick={() => { credentials.current = null; go('login'); }}><ArrowLeft size={15} aria-hidden="true"/>{t('Вернуться ко входу')}</button>
    </div>
    {codeKind === 'recovery' && <p className="auth-help"><ShieldQuestion size={16} aria-hidden="true"/>{t('Потеряли телефон и резервные коды? Обратитесь к администратору: он проверит личность и сбросит двухфакторный вход.')}</p>}
  </AuthFrame>;

  return <AuthFrame icon={KeyRound} title={t('Вход в систему FAIZA')} hint={t('Введите рабочий email или логин сотрудника.')}>
    <form onSubmit={submit} aria-labelledby="auth-title">
      <Field label={t('Email или логин')}><input name="login" autoComplete="username" autoCapitalize="none" spellCheck={false} required maxLength={254} autoFocus/></Field>
      <Field label={t('Пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
      {error && <p className="error" role="alert">{error}</p>}
      <button className="button primary wide" disabled={busy}>{busy ? t('Вход…') : t('Войти')}<ArrowRight size={18} aria-hidden="true"/></button>
    </form>
    {appleEnabled && <div className="apple-login"><button className="button wide apple-button" type="button" disabled={busy} onClick={() => window.location.assign('/api/auth/apple/start')}>{t('Войти с Apple')}</button></div>}
    <div className="auth-links"><button className="auth-link" type="button" disabled={busy} onClick={() => go('forgot')}>{t('Забыли пароль?')}</button></div>
  </AuthFrame>;
}

function Forgot({sent, onSent, onBack}) {
  const [error, setError] = useState(''), [busy, setBusy] = useState(false);
  async function submit(event) {
    event.preventDefault();
    if (busy) return;
    setBusy(true); setError('');
    try { await api('/auth/forgot-password', {method: 'POST', body: Object.fromEntries(new FormData(event.currentTarget))}); onSent(); }
    // Технический сбой не выдаётся за успешную отправку письма.
    catch (failure) { setError(failure.status === 429 ? t('Слишком много запросов. Повторите через несколько минут.') : failure.message); }
    finally { setBusy(false); }
  }
  if (sent) return <AuthFrame icon={MailCheck} title={t('Проверьте почту')} hint={t('Если этому адресу соответствует активная учётная запись, на него отправлено письмо со ссылкой. Ссылка одноразовая и действует ограниченное время.')}>
    <p className="auth-help"><LifeBuoy size={16} aria-hidden="true"/>{t('Письмо не пришло за 10 минут? Проверьте папку «Спам» или обратитесь к администратору.')}</p>
    <div className="auth-links"><button className="auth-link" type="button" onClick={onBack}><ArrowLeft size={15} aria-hidden="true"/>{t('Вернуться ко входу')}</button></div>
  </AuthFrame>;
  return <AuthFrame icon={Mail} title={t('Восстановить доступ')} hint={t('Введите рабочий email, который администратор указал в вашей учётной записи.')}>
    <form onSubmit={submit} aria-labelledby="auth-title">
      <Field label={t('Рабочий email')}><input name="email" type="email" autoComplete="email" autoCapitalize="none" required maxLength={254} autoFocus/></Field>
      {error && <p className="error" role="alert">{error}</p>}
      <button className="button primary wide" disabled={busy}>{busy ? t('Отправка…') : t('Получить ссылку')}<ArrowRight size={18} aria-hidden="true"/></button>
    </form>
    <p className="auth-help"><LifeBuoy size={16} aria-hidden="true"/>{t('Входите по короткому логину без почты? Пароль сбросит администратор.')}</p>
    <div className="auth-links"><button className="auth-link" type="button" onClick={onBack}><ArrowLeft size={15} aria-hidden="true"/>{t('Вернуться ко входу')}</button></div>
  </AuthFrame>;
}

function ResetPassword({token, onExit}) {
  const [state, setState] = useState('checking'), [error, setError] = useState(''), [busy, setBusy] = useState(false);
  const [password, setPassword] = useState(''), [confirm, setConfirm] = useState('');
  useEffect(() => {
    const controller = new AbortController();
    if (!token) { setState('invalid'); return; }
    api('/auth/reset-password/check', {method: 'POST', body: {token}, signal: controller.signal})
      .then(() => setState('form'))
      .catch(failure => { if (failure.name === 'AbortError') return;
        // Сервер без проверки ссылки (404): форма открывается, ошибка придёт при сохранении.
        setState(failure.code === 'token_expired' ? 'expired' : failure.code === 'token_invalid' ? 'invalid' : failure.status === 404 ? 'form' : 'network'); setError(failure.message); });
    return () => controller.abort();
  }, [token]);
  async function submit(event) {
    event.preventDefault();
    if (busy) return;
    if (!passwordChecks(password, confirm).every(([, ok]) => ok)) { setError(t('Пароль не соответствует требованиям.')); return; }
    setBusy(true); setError('');
    try { await api('/auth/reset-password', {method: 'POST', body: {token, newPassword: password}}); setPassword(''); setConfirm(''); setState('done'); }
    catch (failure) { if (failure.code === 'token_expired') setState('expired'); else if (failure.code === 'token_invalid') setState('invalid'); else setError(failure.message); }
    finally { setBusy(false); }
  }
  const back = <div className="auth-links"><button className="auth-link" type="button" onClick={onExit}><ArrowLeft size={15} aria-hidden="true"/>{t('Вернуться ко входу')}</button></div>;
  if (state === 'checking') return <AuthFrame icon={KeyRound} title={t('Проверка ссылки…')}><span className="loader" role="status" aria-label={t('Проверка ссылки…')}/></AuthFrame>;
  if (state === 'invalid' || state === 'expired') return <AuthFrame icon={CircleX} title={state === 'expired' ? t('Срок действия ссылки истёк') : t('Ссылка недействительна')}
    hint={state === 'expired' ? t('Запросите новую ссылку на экране входа.') : t('Ссылка уже использована или повреждена. Запросите новую ссылку на экране входа.')}>{back}</AuthFrame>;
  if (state === 'network') return <AuthFrame icon={CircleX} title={t('Не удалось проверить ссылку')} hint={error}>
    <button className="button primary wide" onClick={() => window.location.reload()}>{t('Повторить')}</button>{back}</AuthFrame>;
  if (state === 'done') return <AuthFrame icon={Check} title={t('Пароль изменён')} hint={t('Все прежние сеансы завершены. Войдите с новым паролем; если включён двухфакторный вход, потребуется код из приложения.')}>
    <button className="button primary wide" onClick={onExit}>{t('Перейти ко входу')}<ArrowRight size={18} aria-hidden="true"/></button></AuthFrame>;
  return <AuthFrame icon={KeyRound} title={t('Новый пароль')} hint={t('Придумайте пароль, который вы не используете в других системах.')}>
    <form onSubmit={submit} aria-labelledby="auth-title">
      <Field label={t('Новый пароль')}><PasswordInput name="newPassword" required minLength={10} maxLength={256} autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} autoFocus/></Field>
      <Field label={t('Повторите пароль')}><PasswordInput name="confirm" required maxLength={256} autoComplete="new-password" value={confirm} onChange={e => setConfirm(e.target.value)}/></Field>
      <PasswordRules value={password} confirm={confirm}/>
      {error && <p className="error" role="alert">{error}</p>}
      <button className="button primary wide" disabled={busy}>{busy ? t('Сохранение…') : t('Сохранить пароль')}<ArrowRight size={18} aria-hidden="true"/></button>
    </form>{back}
  </AuthFrame>;
}

export function PasswordForm({onDone}) {
  const [error, setError] = useState(''), [busy, setBusy] = useState(false), [password, setPassword] = useState('');
  async function submit(e) {
    e.preventDefault();
    if (busy) return;
    if (!passwordChecks(password).every(([, ok]) => ok)) { setError(t('Пароль не соответствует требованиям.')); return; }
    setBusy(true); setError('');
    try { const session = await api('/auth/change-password', {method: 'POST', body: Object.fromEntries(new FormData(e.target))}); setToken(session.accessToken); onDone(); }
    catch (failure) { setError(failure.message); } finally { setBusy(false); }
  }
  return <form onSubmit={submit}>
    <Field label={t('Текущий пароль')}><PasswordInput name="oldPassword" required maxLength={256} autoComplete="current-password"/></Field>
    <Field label={t('Новый пароль')}><PasswordInput name="newPassword" required minLength={10} maxLength={256} autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)}/></Field>
    <PasswordRules value={password}/>
    <p className="muted">{t('После смены пароля все остальные сеансы завершатся.')}</p>
    {error && <div className="error" role="alert">{error}</div>}
    <button disabled={busy} className="button primary">{busy ? t('Сохранение…') : t('Изменить пароль')}</button>
  </form>;
}

export function PasswordChange({onDone}) {
  return <AuthFrame icon={ShieldCheck} title={t('Защитите вашу учётную запись')} hint={t('Перед началом работы смените первоначальный пароль.')}><PasswordForm onDone={onDone}/></AuthFrame>;
}
