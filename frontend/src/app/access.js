// Какие разделы показывать роли. Это только навигация: каждое действие заново проверяет сервер
// (роли в [Authorize], доступ к кассе в ICashboxAccess). Матрица повторяет серверные правила, чтобы
// сотрудник не видел ссылок, которые закончатся ответом 403.
export const roles = ['admin', 'accountant', 'cashier', 'manager', 'auditor'];

const A = 'admin', B = 'accountant', C = 'cashier', M = 'manager', U = 'auditor';
export const sectionRoles = {
  overview: [A, B, C, M, U],
  dashboard: [A, B, M, U],
  operations: [A, B, C, M, U],
  approvals: [A, B, C, M, U],
  shifts: [A, B, C, M, U],
  transfers: [A, B, C, M, U],
  debts: [A, B, M, U],
  reports: [A, B, M, U],
  branches: [A, B, M],
  company: [A, B, C, M, U],
  partners: [A, B, C, M, U],
  representatives: [A, B, C, M, U],
  cashboxes: [A, B, C, M, U],
  counterparties: [A, B, C, M, U],
  categories: [A, B, C, M, U],
  audit: [A, B, M, U],
  users: [A],
  backups: [A],
  settings: [A],
  security: [A, B, C, M, U]
};

export function canSee(page, userRoles = []) {
  const allowed = sectionRoles[page];
  return Boolean(allowed && userRoles.some(role => allowed.includes(role)));
}

// Права на действия в интерфейсе; сервер проверяет их повторно.
// separated — Security:SeparateAdminDuties: администратор без финансовой роли не изменяет финансовые данные
// (сервер отвечает 403 separation_of_duties), поэтому такие кнопки ему не показываются.
export function abilities(userRoles = [], separated = false) {
  const has = role => userRoles.includes(role);
  const admin = has(A), accountant = admin || has(B);
  const financeBlocked = separated && admin && !has(B) && !has(C) && !has(M);
  return {
    admin,
    accountant,
    financeManage: accountant && !financeBlocked,
    writeDocuments: (accountant || has(C)) && !financeBlocked,
    collect: (accountant || has(M)) && !financeBlocked,
    approve: has(B) || has(M),
    audit: accountant || has(M) || has(U),
    readOnly: !admin && !has(B) && !has(C) && !has(M) && has(U)
  };
}

// Первый раздел, доступный роли: туда ведёт «Главная» и возврат после 403.
export function homePage(userRoles = []) {
  return ['overview', 'dashboard', 'operations', 'security'].find(page => canSee(page, userRoles)) || 'security';
}
