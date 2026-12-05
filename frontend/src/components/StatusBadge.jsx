import React from 'react';
import {Ban, Check, CheckCheck, CircleDot, Clock, FilePen, Lock, Minus, RotateCcw, Truck, TriangleAlert, X} from 'lucide-react';
import {t} from '../i18n/index.js';

// Единый словарь статусов: подпись, тон (цвет) и значок. Статус различается не только цветом, но и значком и текстом.
// Тоны: success — завершено успешно, info — в работе, warning — требует действия, danger — ошибка или риск, neutral — неактивно.
const statuses = {
  active: [t('Активен'), 'success', Check],
  inactive: [t('Отключён'), 'neutral', Minus],
  draft: [t('Черновик'), 'warning', FilePen],
  pending_approval: [t('На согласовании'), 'info', Clock],
  approved: [t('Согласован'), 'success', Check],
  rejected: [t('Отклонён'), 'danger', X],
  posted: [t('Проведён'), 'success', CheckCheck],
  cancelled: [t('Отменён'), 'neutral', Ban],
  reversed: [t('Сторнирован'), 'neutral', RotateCcw],
  overdue: [t('Просрочен'), 'danger', TriangleAlert],
  partially_paid: [t('Частично оплачен'), 'info', CircleDot],
  paid: [t('Оплачен'), 'success', CheckCheck],
  in_transit: [t('В пути'), 'info', Truck],
  delivered: [t('Доставлен'), 'success', CheckCheck],
  blocked: [t('Заблокирован'), 'danger', Lock],
  open: [t('Открыта'), 'success', CircleDot],
  closed: [t('Закрыта'), 'neutral', Lock],
};

// Совместимость: прежние классы status-* используются в таблицах документов.
const legacyClass = {pending_approval: 'pending'};
export const approvalStatus = Object.fromEntries(Object.entries(statuses).map(([key, [label]]) => [key, [label, legacyClass[key] || key]]));

export function StatusBadge({status, label}) {
  const [text, tone, Icon] = statuses[status] || [status, 'neutral', CircleDot];
  return <span className={`badge status-badge tone-${tone} status-${legacyClass[status] || status}`}>
    <Icon aria-hidden="true" size={12} strokeWidth={2.4}/>{label || text}
  </span>;
}
