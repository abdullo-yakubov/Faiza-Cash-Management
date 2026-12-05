import React, {useState} from 'react';

// Инициалы: первые буквы двух первых слов ФИО (пометки в скобках не учитываются).
export function initials(fullName) {
  const words = String(fullName || '').replace(/\(.*?\)/g, ' ').trim().split(/\s+/).filter(Boolean);
  return (words.slice(0, 2).map(w => w[0]).join('') || '?').toUpperCase();
}

// Аватар сотрудника. Изображение загружается только по защищённому адресу API (с cookie/токеном не через src),
// поэтому сюда передаётся уже готовый object URL или null; без фото показываются инициалы.
export function Avatar({name, src, size = 40, className = ''}) {
  const [failed, setFailed] = useState(false);
  return <span className={'fz-avatar ' + className} style={{'--avatar-size': size + 'px'}} aria-hidden="true">
    {src && !failed ? <img src={src} alt="" width={size} height={size} onError={() => setFailed(true)}/> : initials(name)}
  </span>;
}
