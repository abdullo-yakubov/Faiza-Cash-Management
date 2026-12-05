import React from 'react';
import {t} from '../i18n/index.js';

// Статусы документа: draft → (pending_approval → approved | rejected) → posted.
export const approvalStatus = {
  active: [t('Активен'), 'active'], inactive: [t('Отключён'), 'inactive'],
  draft: [t('Черновик'), 'draft'], pending_approval: [t('На согласовании'), 'pending'], approved: [t('Согласован'), 'approved'],
  rejected: [t('Отклонён'), 'rejected'], posted: [t('Проведён'), 'posted']
};

export function StatusBadge({status}) {
  const [label, style] = approvalStatus[status] || [status, 'draft'];
  return <span className={'badge status-' + style}>{label}</span>;
}
