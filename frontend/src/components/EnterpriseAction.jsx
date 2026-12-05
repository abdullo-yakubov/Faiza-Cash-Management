import React, {useRef, useState} from 'react';
import {Dialog} from './Dialog.jsx';
import {Field} from './ui.jsx';
import {api} from '../services/api.js';
import {t} from '../i18n/index.js';

export function EnterpriseAction({title, path, method = 'POST', onClose, onSaved, serialize, children}) {
  const requestKey = useRef(null);
  const submitting = useRef(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  async function submit(event) {
    event.preventDefault();
    if (submitting.current) return;
    submitting.current = true;
    setBusy(true);
    setError('');
    try {
      requestKey.current ??= crypto.randomUUID();
      const values = Object.fromEntries(new FormData(event.currentTarget));
      const body = serialize?.(values, requestKey.current);
      await api(typeof path === 'function' ? path(values) : path, {method, body});
      onSaved();
      onClose();
    } catch (failure) {
      setError(failure.message);
    } finally {
      submitting.current = false;
      setBusy(false);
    }
  }

  return <Dialog title={title} busy={busy} onClose={onClose}
    footer={<><button type="button" className="button secondary" disabled={busy} onClick={onClose}>{t('Отмена')}</button>
      <button type="submit" form="enterprise-action" className="button primary" disabled={busy}>{t('Подтвердить')}</button></>}>
    <form id="enterprise-action" onSubmit={submit}>
      <fieldset disabled={busy} style={{border: 0, margin: 0, padding: 0}}>
        {children}
      </fieldset>
      {error && <p className="error" role="alert">{error}</p>}
    </form>
  </Dialog>;
}

export function OptionField({label, name, options, required = true}) {
  return <Field label={label}><select name={name} defaultValue="" required={required}>
    <option value="">{t('Выберите')}</option>
    {options.map(([id, text]) => <option key={id} value={id}>{text}</option>)}
  </select></Field>;
}
