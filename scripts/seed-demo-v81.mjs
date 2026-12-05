// Демонстрационные данные V8.1: 3 филиала, 6 касс, 16 сотрудников, 15 торговых представителей,
// 30 контрагентов, 60 смен, около 500 кассовых операций, 50 переводов, 40 задолженностей,
// примеры согласований, расхождений смен и событий безопасности.
//
// Все записи создаются через REST API, то есть через ту же доменную логику, что и в работе:
// сверка смен, лимиты, согласование, нумерация и аудит. Данные вымышленные.
//
// Запуск (только локальная учебная или демонстрационная база, без обязательной 2FA):
//   FAIZA_DEMO=1 node scripts/seed-demo-v81.mjs            # API http://127.0.0.1:5080
//   FAIZA_DEMO=1 FAIZA_API=http://127.0.0.1:5081 FAIZA_ADMIN_PASSWORD=... node scripts/seed-demo-v81.mjs
// Пароли демонстрационных сотрудников генерируются случайно и пишутся только в .runtime/demo-credentials.json (вне Git).
// Повторный запуск ничего не дублирует: при наличии сотрудника demo.admin1 наполнение пропускается.
import fs from 'node:fs';
import crypto from 'node:crypto';

if (process.env.FAIZA_DEMO !== '1') { console.error('Генератор включается явно: FAIZA_DEMO=1. Не запускайте его на рабочей базе.'); process.exit(1); }
const base = new URL(process.env.FAIZA_API || 'http://127.0.0.1:5080');
if (!['127.0.0.1', 'localhost', '[::1]'].includes(base.hostname)) { console.error('Генератор работает только с локальным API.'); process.exit(1); }
const local = fs.existsSync('.runtime/local.json') ? JSON.parse(fs.readFileSync('.runtime/local.json', 'utf8')) : {};
const adminLogin = process.env.FAIZA_ADMIN_LOGIN || local.Seed__AdminLogin || 'admin';
const adminPassword = process.env.FAIZA_ADMIN_PASSWORD || local.Seed__AdminPassword;
if (!adminPassword) { console.error('Укажите FAIZA_ADMIN_PASSWORD.'); process.exit(1); }

const sleep = ms => new Promise(r => setTimeout(r, ms));
const sessions = new Map();
async function raw(path, {method = 'GET', body, token} = {}) {
  for (let attempt = 0; attempt < 5; attempt++) {
    const r = await fetch(new URL('/api' + path, base), {method, headers: {'Content-Type': 'application/json', 'X-Faiza-Request': '1', 'User-Agent': 'faiza-demo-seeder', ...(token ? {Authorization: 'Bearer ' + token} : {})}, body: body === undefined ? undefined : JSON.stringify(body)});
    if (r.status === 429) { console.log('  … ограничение частоты, пауза 61 с'); await sleep(61000); continue; }
    return r;
  }
  throw new Error('Слишком много повторов: ' + path);
}
async function login(name, password) {
  const r = await raw('/auth/login', {method: 'POST', body: {login: name, password}});
  const data = await r.json().catch(() => ({}));
  if (r.status !== 200) throw new Error(`Вход ${name}: ${r.status} ${data.detail || ''}`);
  if (data.twoFactorSetupRequired) throw new Error('На этом стенде включена обязательная 2FA (Security:RequireTwoFactor). Генератор рассчитан на учебный стенд без неё.');
  sessions.set(name, {password, token: data.accessToken, user: data.user});
  return data;
}
/** Запрос от имени сотрудника; истёкший токен обновляется повторным входом. */
async function as(name, path, options = {}, expected = [200, 201, 204]) {
  let s = sessions.get(name);
  let r = await raw(path, {...options, token: s.token});
  if (r.status === 401) { await login(name, s.password); s = sessions.get(name); r = await raw(path, {...options, token: s.token}); }
  const text = await r.text();
  if (!expected.includes(r.status)) throw new Error(`${name} ${options.method || 'GET'} ${path}: ${r.status} ${text}`);
  return text ? JSON.parse(text) : null;
}
const key = () => crypto.randomUUID();
const money = cents => (cents / 100).toFixed(2);
let seed = 81;
const rand = n => { seed = (seed * 1103515245 + 12345) % 2147483648; return seed % n; };

await login(adminLogin, adminPassword);
if (sessions.get(adminLogin).user.mustChangePassword) throw new Error('Сначала смените первоначальный пароль администратора.');
const existing = await as(adminLogin, '/users?q=demo.admin1');
if (existing.items.length) { console.log('Демонстрационные данные уже созданы (найден demo.admin1). Ничего не изменено.'); process.exit(0); }

const security = await as(adminLogin, '/settings/security').catch(() => null);
await as(adminLogin, '/settings/security', {method: 'PUT', body: {idleLockMinutes: 60, approvalThreshold: '3000.00'}});
const currency = (await as(adminLogin, '/currencies'))[0];
const branches = (await as(adminLogin, '/branches')).filter(b => ['Душанбе', 'Худжанд', 'Бохтар'].includes(b.city)).sort((a, b) => a.id - b.id);
if (branches.length !== 3) throw new Error('Не найдены филиалы Душанбе, Худжанд, Бохтар.');

// Кассы: по две в филиале, коды формируются автоматически.
const boxes = [];
for (const branch of branches) for (const n of [1, 2])
  boxes.push({...(await as(adminLogin, '/cashboxes', {method: 'POST', body: {name: `Касса ${n} · ${branch.city} (демо)`, currencyId: currency.id, balanceLimit: n === 1 ? '500000.00' : null, branchId: branch.id}})), branch});
console.log('Кассы:', boxes.map(b => b.code).join(', '));

// Сотрудники.
const credentials = {};
const staff = {admins: [], accountants: [], cashiers: [], managers: [], auditors: [], representatives: [], storekeepers: [], sales_reps: [], logisticians: [], marketers: []};
const names = ['Рахимов Далер', 'Каримова Нилуфар', 'Саидов Фарход', 'Юсупова Мадина', 'Назаров Бахтиёр', 'Олимова Шахло', 'Ходжаев Сухроб', 'Азимова Зарина', 'Шарипов Илхом', 'Мирзоева Гулнора',
  'Давлатов Акмал', 'Раджабова Парвина', 'Султонов Комрон', 'Холова Мехрангез', 'Исмоилов Джамшед', 'Набиева Фарангис'];
let nameIndex = 0;
async function person(group, role, index, boxIds, extraName) {
  const loginName = `demo.${group.slice(0, -1)}${index}`, password = crypto.randomBytes(12).toString('hex') + 'Aa1';
  const fullName = extraName || `${names[nameIndex++ % names.length]} (демо)`;
  const user = await as(adminLogin, '/users', {method: 'POST', body: {login: loginName, email: `${loginName}@faiza-demo.tj`, password, fullName, roles: [role], mustChangePassword: false}}, [201]);
  for (const cashboxId of boxIds) await as(adminLogin, '/access', {method: 'POST', body: {userId: user.id, cashboxId}});
  credentials[loginName] = {password, role, fullName};
  staff[group].push({...user, login: loginName, password});
  return user;
}
const allBoxes = boxes.map(b => b.id);
for (let i = 1; i <= 2; i++) await person('admins', 'admin', i, []);
for (let i = 1; i <= 3; i++) await person('accountants', 'accountant', i, boxes.filter(b => b.branch.id === branches[i - 1].id).map(b => b.id));
for (let i = 1; i <= 6; i++) await person('cashiers', 'cashier', i, [boxes[i - 1].id]);
for (let i = 1; i <= 3; i++) await person('managers', 'manager', i, boxes.filter(b => b.branch.id === branches[i - 1].id).map(b => b.id));
for (let i = 1; i <= 2; i++) await person('auditors', 'auditor', i, allBoxes);
// V10.1: ERP-роли. Касса нужна только для определения филиала (BranchScope); кассовые разделы им закрыты.
for (const [group, role] of [['storekeepers', 'storekeeper'], ['sales_reps', 'sales_rep'], ['logisticians', 'logistician'], ['marketers', 'marketer']])
  await person(group, role, 1, [boxes[0].id]);
for (let i = 1; i <= 15; i++) await person('representatives', 'cashier', i, [], `Торговый представитель ${String(i).padStart(2, '0')} (демо)`);
fs.mkdirSync('.runtime', {recursive: true});
// Тестовые прогоны передают свой путь (FAIZA_DEMO_CREDENTIALS), чтобы не перезаписать пароли демо-стенда.
const credentialsFile = process.env.FAIZA_DEMO_CREDENTIALS || '.runtime/demo-credentials.json';
if (!credentialsFile.split(String.fromCharCode(92)).join('/').startsWith('.runtime/')) { console.error('Файл паролей должен находиться в игнорируемом каталоге .runtime/.'); process.exit(1); }
fs.writeFileSync(credentialsFile, JSON.stringify(credentials, null, 2), {mode: 0o600});
console.log('Сотрудники созданы, пароли: ' + credentialsFile);

// Справочники.
const categories = {income: ['Выручка от реализации (демо)', 'Возврат подотчётных средств (демо)', 'Начальный остаток кассы (демо)', 'Поступление от покупателей (демо)'],
  expense: ['Расчёты с поставщиками (демо)', 'Хозяйственные расходы (демо)', 'Подотчётные суммы (демо)', 'Транспортные расходы (демо)', 'Сдача выручки в банк (демо)']};
for (const [type, list] of Object.entries(categories)) for (const name of list) await as(adminLogin, '/categories', {method: 'POST', body: {name, type, parentId: null}});
const allCategories = await as(adminLogin, '/categories');
const cat = name => allCategories.find(c => c.name === name).id;
const partyNames = ['Сомон Трейд', 'Ориён Снаб', 'Памир Агро', 'Хатлон Фуд', 'Вахш Опт', 'Зарафшон Маркет', 'Регар Строй', 'Истаравшан Текстиль', 'Нурек Энерго', 'Куляб Фрукт',
  'Худжанд Пласт', 'Душанбе Молоко', 'Бохтар Хлеб', 'Сугд Логистик', 'Гиссар Мебель', 'Турсунзаде Металл', 'Канибадам Сад', 'Пенджикент Ковры', 'Исфара Абрикос', 'Яван Хлопок',
  'Рогун Бетон', 'Варзоб Вода', 'Файзабад Мёд', 'Шахринав Сыр', 'Вахдат Обувь', 'Леваканд Рис', 'Дангара Масло', 'Муминабад Чай', 'Джаббор Расулов Строй', 'Тавильдара Лес'];
for (const [i, name] of partyNames.entries()) await as(adminLogin, '/counterparties', {method: 'POST', body: {name: `ООО «${name}» (демо)`, kind: i % 3 === 0 ? 'supplier' : 'client', taxCode: String(500000000 + i * 7919), contact: null}});
const parties = (await as(adminLogin, '/counterparties')).filter(p => p.name.endsWith('(демо)'));

// Входы сотрудников, которые работают с деньгами.
for (const p of [...staff.accountants, ...staff.cashiers, ...staff.managers]) await login(p.login, p.password);
const accountantOf = box => staff.accountants[branches.findIndex(b => b.id === box.branch.id)].login;
const managerOf = box => staff.managers[branches.findIndex(b => b.id === box.branch.id)].login;
const cashierOf = box => staff.cashiers[boxes.indexOf(box)].login;

// Десять рабочих дней до вчерашнего включительно: 6 касс × 10 дней = 60 смен.
const today = new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date());
const days = Array.from({length: 10}, (_, i) => { const d = new Date(today + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() - 10 + i); return d.toISOString().slice(0, 10); });
const stats = {operations: 0, transfers: 0, approvals: 0, rejections: 0, differences: 0, settlements: 0, allocations: 0};
const balance = async (box, date) => (await as(accountantOf(box), `/cashboxes/${box.id}/balance?date=${date}`)).balance;
const incomes = [];
for (const [dayIndex, date] of days.entries()) {
  const shifts = new Map();
  for (const box of boxes) {
    const opener = dayIndex % 2 === 0 ? cashierOf(box) : accountantOf(box);
    shifts.set(box.id, await as(opener, '/shifts/open', {method: 'POST', body: {cashboxId: box.id, date, openingBalance: await balance(box, date)}}, [201]));
    if (dayIndex === 0) {
      const start = await as(accountantOf(box), '/operations', {method: 'POST', body: {cashboxId: box.id, date, type: 'income', amount: '40000.00', description: 'Начальный остаток кассы по акту инвентаризации (демо)', categoryId: cat('Начальный остаток кассы (демо)'), requestKey: key()}}, [201]);
      await as(accountantOf(box), `/operations/${start.id}/post`, {method: 'POST', body: {expectedVersion: start.version}}); stats.operations++;
    }
    // Около восьми операций на кассу в день.
    const count = dayIndex === 0 ? 8 : 9;
    for (let i = 0; i < count && stats.operations < 500; i++) {
      const author = cashierOf(box), party = parties[rand(parties.length)];
      const isIncome = rand(100) < 58;
      const type = isIncome ? 'income' : 'expense';
      const category = isIncome ? categories.income[[0, 1, 3][rand(3)]] : categories.expense[rand(4)];
      const big = !isIncome && rand(100) < 8;
      const amount = money(big ? 300000 + rand(250000) : (isIncome ? 50000 + rand(450000) : 10000 + rand(180000)));
      const row = await as(author, '/operations', {method: 'POST', body: {cashboxId: box.id, date, type, amount, description: `${isIncome ? 'Оплата от' : 'Оплата'} ${party.name} по счёту №${1000 + stats.operations}`, categoryId: cat(category), counterpartyId: party.id, requestKey: key()}}, [201]);
      let current = row;
      if (row.requiresApproval) {
        current = await as(author, `/operations/${row.id}/submit`, {method: 'POST', body: {expectedVersion: row.version}});
        if (rand(5) === 0) {
          await as(managerOf(box), `/operations/${row.id}/reject`, {method: 'POST', body: {expectedVersion: current.version, reason: 'Нет счёта поставщика, приложите документ (демо)'}});
          stats.rejections++; continue;
        }
        current = await as(rand(2) ? managerOf(box) : accountantOf(box), `/operations/${row.id}/approve`, {method: 'POST', body: {expectedVersion: current.version}});
        stats.approvals++;
      }
      const posted = await as(author, `/operations/${row.id}/post`, {method: 'POST', body: {expectedVersion: current.version}}, [200, 409]);
      if (posted?.status === 'posted') { stats.operations++; if (type === 'income') incomes.push({...posted, counterpartyId: party.id, box}); }
    }
  }
  // Пять переводов в день между кассами одного филиала.
  for (let t = 0; t < 5; t++) {
    const branchBoxes = boxes.filter(b => b.branch.id === branches[t % 3].id);
    const [source, target] = t % 2 ? branchBoxes : [...branchBoxes].reverse();
    const r = await raw('/transfers', {method: 'POST', token: sessions.get(accountantOf(source)).token, body: {sourceCashboxId: source.id, targetCashboxId: target.id, date, amount: money(100000 + rand(400000)), description: `Подкрепление кассы ${target.code} (демо)`, requestKey: key()}});
    if (r.status === 201) stats.transfers++;
  }
  // Закрытие смен; примерно каждая десятая — с расхождением и пояснением.
  for (const box of boxes) {
    const expected = await balance(box, date);
    const withDifference = rand(10) === 0;
    const closingBalance = withDifference ? money(Math.round(Number(expected) * 100) - (1000 + rand(5000))) : expected;
    const closer = cashierOf(box);
    await as(closer, `/shifts/${shifts.get(box.id).id}/close`, {method: 'POST', body: withDifference ? {closingBalance, note: 'Недостача при пересчёте, составлен акт (демо)'} : {closingBalance}});
    if (withDifference) {
      stats.differences++;
      await as(managerOf(box), `/shifts/${shifts.get(box.id).id}/difference-review`, {method: 'POST', body: {decision: rand(3) ? 'approve' : 'reject', note: 'Рассмотрено руководителем филиала (демо)'}});
    }
  }
  console.log(`${date}: операций ${stats.operations}, переводов ${stats.transfers}`);
}

// Задолженности: 40 штук, часть погашена частично или полностью проведёнными приходами.
const due = new Date(today + 'T00:00:00Z');
for (let i = 0; i < 40; i++) {
  const box = boxes[i % 6], party = parties[i % parties.length];
  const dueDate = new Date(due); dueDate.setUTCDate(due.getUTCDate() + (i % 4 === 0 ? -5 : 7 + i));
  const settlement = await as(accountantOf(box), '/settlements', {method: 'POST', body: {counterpartyId: party.id, direction: 'receivable', basisType: ['order', 'delivery', 'manual'][i % 3], basisReference: `Накладная №${7000 + i} (демо)`, totalAmount: money(200000 + rand(800000)), dueDate: dueDate.toISOString().slice(0, 10), branchId: box.branch.id, responsibleId: staff.managers[branches.findIndex(b => b.id === box.branch.id)].id, requestKey: key()}}, [200, 201]);
  stats.settlements++;
  const payment = incomes.find(x => x.counterpartyId === party.id && !x.used && x.box.branch.id === box.branch.id);
  if (payment && i % 2 === 0) {
    payment.used = true;
    const amount = money(Math.min(Math.round(Number(payment.amount) * 100), Math.round(Number(settlement.totalAmount) * 100)) / (i % 4 === 0 ? 1 : 2) | 0);
    const r = await raw(`/settlements/${settlement.id}/allocate`, {method: 'POST', token: sessions.get(accountantOf(box)).token, body: {operationId: payment.id, amount}});
    if (r.ok) stats.allocations++;
  }
}

// ---------- ERP V10.1.1: склады, машины Van Selling, товары с партиями (FEFO), закупки, CRM-сегменты, заказы, оборудование ----------
const erp = {warehouses: 0, products: 0, receipts: 0, orders: 0, equipment: 0};
const productNames = [['DEMO-TEA-100', 'Чай чёрный 100 г (демо)', 540], ['DEMO-TEA-250', 'Чай зелёный 250 г (демо)', 540], ['DEMO-OIL-1L', 'Масло подсолнечное 1 л (демо)', 365],
  ['DEMO-RICE-5', 'Рис девзира 5 кг (демо)', 720], ['DEMO-MILK-1', 'Молоко 1 л (демо)', 14], ['DEMO-JUICE-1', 'Сок абрикосовый 1 л (демо)', 240],
  ['DEMO-WATER-05', 'Вода питьевая 0,5 л (демо)', 365], ['DEMO-CHEESE', 'Сыр брынза 400 г (демо)', 30]];
const lead = staff.managers[0].login;
const products = [];
for (const [sku, name, shelfLifeDays] of productNames) {
  products.push((await as(lead, '/distribution/products', {method: 'POST', body: {sku, name, barcode: null, brandId: null, manufacturerId: null, categoryId: null, baseUnit: 'pcs',
    storageCondition: shelfLifeDays < 60 ? 'chilled' : 'dry', shelfLifeDays, minStock: 40, weightKg: 0.5, trackLots: true, imageUrl: null, imageSource: null}})).id);
  erp.products++;
}
const suppliers = parties.filter((_, i) => i % 3 === 0), customers = parties.filter((_, i) => i % 3 !== 0);
const channels = ['traditional', 'modern', 'horeca', 'wholesale'];
for (const [i, s] of suppliers.entries()) await as(lead, `/distribution/partners/${s.id}`, {method: 'PUT', body: {isCustomer: false, isSupplier: true, isManufacturer: false, paymentTermsDays: 14 + i % 3 * 7, creditLimit: null, status: 'active', note: null}});
for (const [i, c] of customers.entries()) await as(lead, `/distribution/partners/${c.id}`, {method: 'PUT', body: {isCustomer: true, isSupplier: false, isManufacturer: false, paymentTermsDays: 7 + i % 4 * 7,
  creditLimit: money(500000 + rand(40) * 50000), status: 'active', note: null, segment: ['A', 'B', 'B', 'C', 'C'][i % 5], channel: channels[i % 4],
  region: branches[i % branches.length].city, address: `ул. Демонстрационная, ${10 + i}`}});
const priceList = (await as(lead, '/distribution/price-lists', {method: 'POST', body: {code: 'DEMO-SALE', name: 'Отпускные цены (демо)', kind: 'sale'}})).id;
for (const [i, product] of products.entries()) await as(lead, '/distribution/prices', {method: 'POST', body: {priceListId: priceList, productId: product, price: money(800 + i * 450), validFrom: days[0]}});
const plusDays = n => { const d = new Date(today + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
for (const [b, branch] of branches.entries()) {
  const manager = staff.managers[b].login, code = ['DYU', 'KHU', 'BOK'][b] ?? 'BR' + b;
  const warehouse = (await as(manager, '/distribution/warehouses', {method: 'POST', body: {branchId: branch.id, code: 'WH-' + code, name: `Склад ${branch.city} (демо)`}})).id;
  const zone = (await as(manager, `/distribution/warehouses/${warehouse}/zones`, {method: 'POST', body: {code: 'DRY', name: 'Сухой склад', storageCondition: 'dry', kind: 'storage'}})).id;
  const cell = (await as(manager, `/distribution/warehouses/${warehouse}/locations`, {method: 'POST', body: {zoneId: zone, code: 'A-01'}})).id;
  const coldZone = (await as(manager, `/distribution/warehouses/${warehouse}/zones`, {method: 'POST', body: {code: 'COLD', name: 'Холодильная камера', storageCondition: 'chilled', kind: 'storage'}})).id;
  const coldCell = (await as(manager, `/distribution/warehouses/${warehouse}/locations`, {method: 'POST', body: {zoneId: coldZone, code: 'C-01'}})).id;
  const vehicle = (await as(manager, '/distribution/vehicles', {method: 'POST', body: {branchId: branch.id, plateNumber: `${1000 + b * 111} TJ 0${b + 1}`, model: 'Фургон (демо)', capacityKg: '1500', refrigerated: b === 0}})).id;
  const van = (await as(manager, '/distribution/warehouses', {method: 'POST', body: {branchId: branch.id, code: 'VAN-' + code, name: `Машина ${branch.city} (демо)`, kind: 'vehicle', vehicleId: vehicle}})).id;
  erp.warehouses += 2;
  // Закупка с партиями: часть сроков годности истекает в ближайшие 3 недели — для FEFO и вопроса ассистента о партиях.
  const supplier = suppliers[b % suppliers.length].id;
  const po = (await as(manager, '/distribution/purchase-orders', {method: 'POST', body: {supplierId: supplier, warehouseId: warehouse, orderDate: days[2], expectedDate: null, note: null,
    lines: products.map((productId, i) => ({productId, quantity: 60 + i * 10, unitPrice: money(500 + i * 300)})), requestKey: key()}})).id;
  await as(manager, `/distribution/purchase-orders/${po}/order`, {method: 'POST'});
  await as(manager, `/distribution/purchase-orders/${po}/receive`, {method: 'POST', body: {requestKey: key(), date: days[3], reason: null,
    lines: products.map((productId, i) => ({productId, quantity: 60 + i * 10 - (i % 3 === 0 ? 30 : 0), lotNumber: `L-${code}-${i + 1}`, productionDate: null,
      expiryDate: plusDays(i === 4 || i === 7 ? 6 + b * 4 : 180 + i * 30), locationId: productNames[i][2] < 60 ? coldCell : cell}))}});
  erp.receipts++;
  // Заказы: Pre-selling со склада филиала и Van Selling с машины.
  const branchCustomers = customers.filter((_, i) => i % branches.length === b).slice(0, 4);
  for (const [i, customer] of branchCustomers.entries()) {
    const vanSale = i === 3;
    await as(manager, '/distribution/sales-orders', {method: 'POST', body: {customerId: customer.id, warehouseId: vanSale ? van : warehouse, priceListId: priceList, representativeId: null,
      orderDate: today, deliveryDate: vanSale ? null : plusDays(1 + i), note: null, salesMode: vanSale ? 'van_selling' : 'pre_selling',
      lines: [{productId: products[i], quantity: 5 + i * 3, unitPrice: null, discountPercent: i === 0 ? 5 : 0}, {productId: products[i + 4], quantity: 4, unitPrice: null, discountPercent: 0}], requestKey: key()}});
    erp.orders++;
  }
  // Торговое оборудование: два холодильника у клиентов, витрина на складе.
  for (const [i, kind] of ['fridge', 'fridge', 'showcase'].entries()) {
    const item = await as(manager, '/distribution/equipment', {method: 'POST', body: {code: `EQ-${code}-${i + 1}`, kind, model: kind === 'fridge' ? 'Холодильник-витрина 400 л (демо)' : 'Витрина торговая (демо)', serialNumber: `SN-${code}-${100 + i}`, branchId: branch.id, note: null}});
    if (i < 2 && branchCustomers[i]) await as(manager, `/distribution/equipment/${item.id}/move`, {method: 'POST', body: {action: 'install', version: item.version, customerId: branchCustomers[i].id, date: days[5 + i], reason: null}});
    erp.equipment++;
  }
}
console.log('ERP:', JSON.stringify(erp));

// События безопасности: неудачные входы и ручная блокировка рабочего места.
for (const name of ['demo.cashier1', 'demo.unknown']) await raw('/auth/login', {method: 'POST', body: {login: name, password: 'неверный-пароль-1'}});
await as('demo.cashier2', '/auth/lock', {method: 'POST'});
await as(adminLogin, '/settings/security', {method: 'PUT', body: {idleLockMinutes: security?.idleLockMinutes ?? 3}});
console.log('Готово:', JSON.stringify(stats));
