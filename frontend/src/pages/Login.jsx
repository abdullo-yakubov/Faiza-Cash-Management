import React, {useEffect, useState} from 'react';
import {ArrowRight, KeyRound, Mail, Wallet} from 'lucide-react';
import {api, setToken} from '../services/api';
import {sessionUser} from '../services/contracts.js';
import {Brand, Field, LanguageButton} from '../components/ui';
import {PasswordInput} from '../components/PasswordInput';
import {t} from '../i18n/index.js';

const screens = {
  login: [t('Вход в кассу'), t('Введите рабочий email или логин сотрудника.'), t('Войти')],
  forgot: [t('Восстановить доступ'), t('Введите рабочий email, который администратор указал как ваш логин.'), t('Получить письмо')],
  reset: [t('Новый пароль'), t('Используйте от 10 до 256 символов, включая буквы и цифры.'), t('Сохранить пароль')]
};

export function Login({onLogin, resetToken, onExitReset}) {
  const [mode, setMode] = useState(resetToken != null ? 'reset' : 'login');
  const [error, setError] = useState(() => window.location.hash === '#apple-error' ? t('Не удалось войти с Apple. Проверьте привязку Apple ID у администратора или войдите по email.') : '');
  const [appleEnabled, setAppleEnabled] = useState(null);
  useEffect(() => {
    if (mode !== 'login') return;
    const controller = new AbortController();
    api('/auth/apple/status', {signal:controller.signal})
      .then(result => {if (!controller.signal.aborted) setAppleEnabled(result.enabled === true);})
      .catch(() => {if (!controller.signal.aborted) setAppleEnabled(false);});
    return () => controller.abort();
  }, [mode]);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  const [codeNeeded, setCodeNeeded] = useState(false);
  const [title, hint, action] = screens[mode];

  function switchMode(next) {
    setError('');
    setMessage('');
    setCodeNeeded(false);
    setMode(next);
  }

  async function submit(event) {
    event.preventDefault();
    if (busy) return;
    const body = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError('');
    setMessage('');
    try {
      if (mode === 'login') {
        const data = await api('/auth/login', {method:'POST', body});
        setToken(data.accessToken);
        onLogin(sessionUser(data));
      } else if (mode === 'forgot') {
        await api('/auth/forgot-password', {method:'POST', body});
        setMessage(t('Если этому адресу соответствует активная учётная запись, вы получите письмо со ссылкой.'));
      } else {
        if (body.newPassword !== body.confirm) throw new Error(t('Введённые пароли различаются.'));
        await api('/auth/reset-password', {method:'POST', body:{token:resetToken, newPassword:body.newPassword}});
        setMessage(t('Пароль изменён. Теперь можно войти с новым паролем.'));
      }
    } catch (failure) {
      if (failure.code === 'two_factor_required') setCodeNeeded(true);
      else setError(failure.message);
    } finally {
      setBusy(false);
    }
  }

  return <main className="login-layout">
    <aside className="login-story"><Brand/>
      <div className="story-content"><Wallet size={44} strokeWidth={1.25}/>
        <h1>{t('Кассовый')}<br/><span>{t('учёт')}</span></h1>
        <p>{t('Смены, движение денег и остатки филиалов в Душанбе, Худжанде и Бохтаре')}</p>
      </div>
      <small>{t('ООО «Фаиза» · Дипломный проект')}</small>
    </aside>
    <section className="login-form"><div className="login-box"><LanguageButton/>
      <span className="login-lock">{mode === 'forgot' ? <Mail/> : <KeyRound/>}</span>
      <h2>{title}</h2><p>{hint}</p>
      {message && <p role="status" className="auth-status">{message}</p>}
      {!message && <form key={mode} onSubmit={submit}>
        {mode === 'login' && <>
          <Field label={t('Email или логин')}><input name="login" autoComplete="username" autoCapitalize="none" spellCheck={false} required maxLength={80}/></Field>
          <Field label={t('Пароль')}><PasswordInput name="password" required maxLength={256} autoComplete="current-password"/></Field>
          {codeNeeded && <><Field label={t('Код из приложения или резервный код')}><input name="code" autoFocus required maxLength={32} autoComplete="one-time-code" autoCapitalize="none" spellCheck={false}/></Field>
            <p className="field-hint">{t('Пароль принят. Введите код двухфакторного входа.')}</p></>}
        </>}
        {mode === 'forgot' && <Field label={t('Рабочий email')}><input name="email" type="email" autoComplete="email" autoCapitalize="none" required maxLength={80}/></Field>}
        {mode === 'reset' && <>
          <Field label={t('Новый пароль')}><PasswordInput name="newPassword" required minLength={10} maxLength={256} autoComplete="new-password"/></Field>
          <Field label={t('Повторите пароль')}><PasswordInput name="confirm" required maxLength={256} autoComplete="new-password"/></Field>
        </>}
        {error && <p className="error" role="alert">{error}</p>}
        <button className="button primary wide" disabled={busy}>{busy ? t('Подождите…') : action}<ArrowRight size={18}/></button>
      </form>}
      {mode === 'login' && appleEnabled && <div className="apple-login">
        <button className="button wide apple-button" type="button" disabled={busy}
          onClick={()=>window.location.assign('/api/auth/apple/start')}>{t('Войти с Apple')}</button>
      </div>}
      <button className="auth-link" type="button" disabled={busy} onClick={()=> mode === 'reset' ? onExitReset() : switchMode(mode === 'login' ? 'forgot' : 'login')}>
        {mode === 'login' ? t('Забыли пароль?') : t('Вернуться ко входу')}
      </button>
      {mode === 'forgot' && <p className="muted">{t('Если вы входите по короткому логину, пароль может сбросить администратор.')}</p>}
    </div></section>
  </main>;
}
export function PasswordForm({onDone}){const[error,setError]=useState(''),[busy,setBusy]=useState(false);return <form onSubmit={async e=>{e.preventDefault();setBusy(true);try{const session=await api('/auth/change-password',{method:'POST',body:Object.fromEntries(new FormData(e.target))});setToken(session.accessToken);onDone();}catch(e){setError(e.message);}finally{setBusy(false);}}}><Field label={t('Текущий пароль')}><PasswordInput name="oldPassword" required maxLength={256} autoComplete="current-password"/></Field><Field label={t('Новый пароль')}><PasswordInput name="newPassword" required minLength={10} maxLength={256} autoComplete="new-password"/></Field><p className="muted">{t('Минимум 10 символов, включая буквы и цифры.')}</p>{error&&<div className="error">{error}</div>}<button disabled={busy} className="button primary">{busy?t('Сохранение…'):t('Изменить пароль')}</button></form>}
export function PasswordChange({onDone}){return <div className="splash"><section className="panel settings-panel"><Brand/><h2>{t('Защитите вашу учётную запись')}</h2><p>{t('Перед началом работы смените первоначальный пароль.')}</p><PasswordForm onDone={onDone}/></section></div>}
