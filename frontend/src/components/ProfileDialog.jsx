import React, {useEffect, useRef, useState} from 'react';
import {Camera, Trash2} from 'lucide-react';
import {Dialog} from './Dialog.jsx';
import {Avatar} from './Avatar.jsx';
import {api, uploadBinary} from '../services/api.js';
import {prepareAvatar, setAvatarVersion, useAvatarSrc} from '../hooks/useAvatar.js';
import {rolesText} from '../utils/format.js';
import {t} from '../i18n/index.js';

const photoErrors = {
  type: () => t('Выберите изображение PNG, JPEG или WebP.'),
  size: () => t('Файл больше 10 МБ. Выберите другое фото.'),
  small: () => t('Фото слишком маленькое: нужно не меньше 32 пикселей.'),
  encode: () => t('Браузер не смог подготовить фото. Попробуйте другой файл.'),
};

// Профиль сотрудника: фото, должность и телефон. ФИО, логин, роли и почту меняет администратор.
export function ProfileDialog({user, onClose}) {
  const [profile, setProfile] = useState(null), [busy, setBusy] = useState(false), [error, setError] = useState(''), [notice, setNotice] = useState('');
  const file = useRef(null);
  const src = useAvatarSrc(user.id);
  useEffect(() => {
    api('/profile').then(p => { setProfile(p); setAvatarVersion(user.id, p.avatar?.version); }).catch(e => setError(e.message));
  }, [user.id]);
  const run = async (action, done) => {
    setBusy(true); setError(''); setNotice('');
    try { await action(); setNotice(done); } catch (e) { setError(photoErrors[e.message]?.() || e.message); } finally { setBusy(false); }
  };
  const choose = event => {
    const picked = event.target.files?.[0];
    event.target.value = '';
    if (picked) run(async () => {
      const result = await uploadBinary('/profile/avatar', await prepareAvatar(picked));
      setAvatarVersion(user.id, result.version);
      setProfile(p => ({...p, avatar: result}));
    }, t('Фото профиля сохранено.'));
  };
  const remove = () => run(async () => {
    await api('/profile/avatar', {method: 'DELETE'});
    setAvatarVersion(user.id, null);
    setProfile(p => ({...p, avatar: null}));
  }, t('Фото профиля удалено.'));
  const save = event => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    run(() => api('/profile', {method: 'PUT', body: {position: form.get('position'), phone: form.get('phone')}}), t('Профиль сохранён.'));
  };
  const footer = <><button type="button" className="button secondary" disabled={busy} onClick={onClose}>{t('Закрыть')}</button>
    <button form="profile-form" className="button primary" disabled={busy || !profile}>{t('Сохранить')}</button></>;
  return <Dialog title={t('Мой профиль')} busy={busy} onClose={onClose} footer={footer}>
    <div className="fz-profile">
      <div className="fz-profile-head">
        <Avatar name={user.fullName} src={src} size={88}/>
        <div>
          <strong>{user.fullName}</strong>
          <span>{rolesText(user.roles)}</span>
          <span className="muted">{user.login}{profile?.email ? ', ' + profile.email : ''}</span>
          <div className="fz-profile-photo-actions">
            <input ref={file} type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={choose}/>
            <button type="button" className="button secondary small" disabled={busy} onClick={() => file.current?.click()}><Camera size={16} aria-hidden="true"/>{profile?.avatar ? t('Заменить фото') : t('Загрузить фото')}</button>
            {profile?.avatar && <button type="button" className="text-btn" disabled={busy} onClick={remove}><Trash2 size={15} aria-hidden="true"/>{t('Удалить фото')}</button>}
          </div>
          <small className="muted">{t('Фото обрезается до квадрата 256×256 и сохраняется без метаданных (EXIF, геопозиция).')}</small>
        </div>
      </div>
      {profile && <form id="profile-form" onSubmit={save} className="fz-profile-form">
        <label className="field"><span>{t('Должность')}</span><input name="position" maxLength={120} defaultValue={profile.position || ''} autoComplete="organization-title"/></label>
        <label className="field"><span>{t('Рабочий телефон')}</span><input name="phone" maxLength={32} inputMode="tel" defaultValue={profile.phone || ''} autoComplete="tel" placeholder="+992 ..."/></label>
      </form>}
      {notice && <p className="success" role="status">{notice}</p>}
      {error && <p className="error" role="alert">{error}</p>}
    </div>
  </Dialog>;
}
