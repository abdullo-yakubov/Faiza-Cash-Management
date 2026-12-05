// Какие разделы показывать роли. Это только навигация: каждое действие заново проверяет сервер
// (роли в [Authorize], доступ к кассе в ICashboxAccess). Матрица повторяет серверные правила, чтобы
// сотрудник не видел ссылок, которые закончатся ответом 403.
export const roles = ['admin', 'accountant', 'cashier', 'manager', 'auditor', 'storekeeper', 'sales_rep', 'logistician', 'marketer'];
// ERP-роли V10.1: сервер открывает им только разделы дистрибуции (ErpRoles.cs, AccessMiddleware).
export const erpRoles = ['storekeeper', 'sales_rep', 'logistician', 'marketer'];
export const erpOnly = (userRoles = []) => userRoles.length > 0 && userRoles.every(role => erpRoles.includes(role));

const A = 'admin', B = 'accountant', C = 'cashier', M = 'manager', U = 'auditor';
// Склад, торговля, логистика, маркетинг — права в DistributionApi.cs (CatalogReaders, StockReaders и т. д.).
const K = 'storekeeper', S = 'sales_rep', L = 'logistician', R = 'marketer';
export const sectionRoles = {
  overview: [A, B, C, M, U],
  dashboard: [A, B, M, U],
  operations: [A, B, C, M, U],
  approvals: [B, C, M, U], // GET /api/approvals: Approvers + cashier + auditor (ApprovalEndpoints.cs)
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
  security: [A, B, C, M, U, K, S, L, R],
  // V10: финансы — FinanceReaders (FinanceSupport.cs), склад и торговля — Readers (DistributionApi.cs),
  // аналитика — любой сотрудник: сервер сам ограничивает выборку доступными кассами и филиалами.
  banks: [A, B, M, U],
  budgets: [A, B, M, U],
  catalog: [A, B, M, U, K, S, L, R],
  profiles: [A, B, M, U, S, R],
  purchases: [A, B, M, U, K],
  sales: [A, B, M, U, S, K, L],
  logistics: [A, B, M, U, L],
  marketing: [A, B, M, U, R],
  equipment: [A, B, M, U, R, S], // EquipmentReaders (EquipmentEndpoints.cs)
  products: [A, B, M, U, K, S, L, R],
  stock: [A, B, M, U, K, S, L],
  stockdocs: [A, B, M, U, K, L],
  warehouses: [A, B, M, U, K, S, L],
  insights: [A, B, C, M, U]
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
  return ['overview', 'dashboard', 'operations', 'sales', 'stock', 'logistics', 'marketing', 'security'].find(page => canSee(page, userRoles)) || 'security';
}
