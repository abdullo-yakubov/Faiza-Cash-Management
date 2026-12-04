// Учебный набор для проверки складских экранов Agent 01 через публичный API дистрибуции.
// Только локальный API и явный флаг: FAIZA_DEMO=1 FAIZA_API=http://127.0.0.1:5292 node tests/e2e/agent01-seed-distribution.mjs
// Все названия помечены «(демо)»: это не сведения о реальном ассортименте компании.
import fs from 'node:fs';
import crypto from 'node:crypto';

if (process.env.FAIZA_DEMO !== '1') { console.error('Укажите FAIZA_DEMO=1. Не запускайте на рабочей базе.'); process.exit(1); }
const base = new URL(process.env.FAIZA_API || 'http://127.0.0.1:5080');
if (!['127.0.0.1', 'localhost'].includes(base.hostname)) { console.error('Только локальный API.'); process.exit(1); }
const local = JSON.parse(fs.readFileSync('.runtime/local.json', 'utf8'));
let token = '';
async function call(path, method = 'GET', body) {
  const r = await fetch(new URL('/api' + path, base), {method, headers: {'X-Faiza-Request': '1', 'Content-Type': 'application/json', ...(token ? {Authorization: 'Bearer ' + token} : {})}, body: body ? JSON.stringify(body) : undefined});
  const text = await r.text();
  if (!r.ok) throw new Error(`${method} ${path}: ${r.status} ${text.slice(0, 300)}`);
  return text ? JSON.parse(text) : null;
}
token = (await call('/auth/login', 'POST', {login: local.Seed__AdminLogin, password: local.Seed__AdminPassword})).accessToken;
if ((await call('/distribution/stock-documents')).length) { console.log('Складские документы уже есть — наполнение пропущено.'); process.exit(0); }

const branches = await call('/branches');
const ensure = async (path, name, body) => (await call(path)).find(x => x.name === name) || await call(path, 'POST', body);
const makers = [['Производитель А (демо)', 'Таджикистан'], ['Производитель Б (демо)', 'Казахстан'], ['Производитель В (демо)', 'Турция']];
const makerIds = [];
for (const [name, country] of makers) makerIds.push((await ensure('/distribution/manufacturers', name, {name, country})).id);
const brandIds = [];
for (const [i, name] of ['Бренд Альфа (демо)', 'Бренд Бета (демо)', 'Бренд Гамма (демо)', 'Бренд Дельта (демо)'].entries())
  brandIds.push((await ensure('/distribution/brands', name, {name, manufacturerId: makerIds[i % makerIds.length]})).id);
const categoryIds = [];
for (const name of ['Напитки (демо)', 'Бакалея (демо)', 'Молочная продукция (демо)']) categoryIds.push((await ensure('/distribution/product-categories', name, {name})).id);
const catalog = [
  ['DEMO-001', 'Сок яблочный 1 л (демо)', 0, 0, 'dry', 365, 120], ['DEMO-002', 'Вода питьевая 1,5 л (демо)', 1, 0, 'dry', 540, 300],
  ['DEMO-003', 'Чай чёрный 100 г (демо)', 2, 1, 'dry', 720, 80], ['DEMO-004', 'Макароны 400 г (демо)', 3, 1, 'dry', 540, 150],
  ['DEMO-005', 'Масло подсолнечное 1 л (демо)', 0, 1, 'dry', 365, 100], ['DEMO-006', 'Йогурт 250 г (демо)', 1, 2, 'chilled', 21, 60],
  ['DEMO-007', 'Сыр 200 г (демо)', 2, 2, 'chilled', 60, 40], ['DEMO-008', 'Молоко 1 л (демо)', 3, 2, 'chilled', 10, 90]
];
const products = [];
const existing = await call('/distribution/products');
for (const [sku, name, b, c, storage, shelf, min] of catalog)
  products.push(existing.find(p => p.sku === sku) || await call('/distribution/products', 'POST', {sku, name, barcode: null, brandId: brandIds[b], manufacturerId: null, categoryId: categoryIds[c], baseUnit: 'pcs', storageCondition: storage, shelfLifeDays: shelf, minStock: min, weightKg: 1, trackLots: true}));

const today = new Intl.DateTimeFormat('sv-SE', {timeZone: 'Asia/Dushanbe'}).format(new Date());
const plus = days => { const d = new Date(today + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + days); return d.toISOString().slice(0, 10); };
for (const [i, branch] of branches.slice(0, 3).entries()) {
  const w = (await call('/distribution/warehouses')).find(x => x.code === 'WH-' + (i + 1)) || await call('/distribution/warehouses', 'POST', {branchId: branch.id, code: 'WH-' + (i + 1), name: 'Склад ' + branch.name + ' (демо)'});
  const zones = await call(`/distribution/warehouses/${w.id}/zones`);
  const zoneOf = async (code, name, storageCondition) => zones.find(z => z.code === code) || {...await call(`/distribution/warehouses/${w.id}/zones`, 'POST', {code, name, storageCondition, kind: 'storage'}), locations: []};
  const cellOf = async (zone, code) => zone.locations?.find(l => l.code === code) || await call(`/distribution/warehouses/${w.id}/locations`, 'POST', {zoneId: zone.id, code});
  const zone = await zoneOf('A', 'Сухой склад (демо)', 'dry');
  const cold = await zoneOf('C', 'Холодильная камера (демо)', 'chilled');
  const dry = await cellOf(zone, 'A-01');
  const chill = await cellOf(cold, 'C-01');
  // Количества различаются по складам; часть позиций намеренно ниже минимального запаса.
  const lines = products.map((p, k) => ({productId: p.id, unit: null, unitQuantity: ((k * 37 + i * 53) % 260) + 20, lotNumber: `L${i + 1}${k + 1}-${today.slice(5, 7)}`,
    productionDate: plus(-20), expiryDate: plus(catalog[k][4] === 'chilled' ? 6 + k + i * 3 : 120 + k * 15), targetLocationId: catalog[k][4] === 'chilled' ? chill.id : dry.id, targetState: 'available'}));
  const doc = await call('/distribution/stock-documents', 'POST', {kind: 'receipt', warehouseId: w.id, targetWarehouseId: null, date: plus(-14), reason: 'Поступление от поставщика (демо)', lines, requestKey: crypto.randomUUID()});
  await call(`/distribution/stock-documents/${doc.id}/post`, 'POST');
  if (i === 0) {
    const lot = (await call('/distribution/stock/lots?warehouseId=' + w.id)).find(l => l.productId === products[0].id);
    await call('/distribution/stock-documents', 'POST', {kind: 'writeoff', warehouseId: w.id, targetWarehouseId: null, date: today, reason: 'Повреждение упаковки (демо)', lines: [{productId: products[0].id, unit: null, unitQuantity: 2, lotId: lot.lotId, locationId: lot.locationId, state: 'available'}], requestKey: crypto.randomUUID()});
  }
}
const suppliers = (await call('/counterparties')).filter(c => c.kind === 'supplier').slice(0, 2);
const warehouses = await call('/distribution/warehouses');
for (const [i, s] of suppliers.entries()) {
  await call(`/distribution/partners/${s.id}`, 'PUT', {isCustomer: false, isSupplier: true, isManufacturer: false, paymentTermsDays: 14, creditLimit: null, status: 'active', note: 'Учебный поставщик (демо)'});
  await call('/distribution/purchase-orders', 'POST', {supplierId: s.id, warehouseId: warehouses[i % warehouses.length].id, orderDate: plus(-3 + i), expectedDate: plus(4 + i), note: null,
    lines: products.slice(i * 3, i * 3 + 3).map((p, k) => ({productId: p.id, quantity: 50 + k * 25, unitPrice: (12.5 + k * 3.75).toFixed(2)})), requestKey: crypto.randomUUID()});
}
console.log(`Готово: товаров ${products.length}, складов ${warehouses.length}, заказов ${suppliers.length}.`);
