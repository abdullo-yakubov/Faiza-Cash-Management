import React from 'react';
import {t} from '../i18n/index.js';

export function Loading() {
  return <div className="v5-skeleton" role="status" aria-label={t('Загрузка')}><i/><i/><i/></div>;
}

export function Select({label, value, onChange, options, placeholder = t('Выберите'), required = true}) {
  return <label className="field"><span>{label}</span>
    <select required={required} value={value} onChange={e => onChange(e.target.value)}>
      {placeholder && <option value="">{placeholder}</option>}
      {options.map(([id, text]) => <option key={id} value={id}>{text}</option>)}
    </select>
  </label>;
}

export const boxOptions = boxes => boxes.filter(x => x.active !== false).map(x => [x.id, x.branch ? `${x.name} · ${x.branch}` : x.name]);

export const basisLabels = {order: t('Заказ'), delivery: t('Поставка'), return: t('Возврат'), manual: t('Вручную')};
