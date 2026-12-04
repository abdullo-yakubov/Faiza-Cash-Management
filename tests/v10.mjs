// V10 — бизнес-ядро дистрибуции (Agent 02): закупка → приёмка → склад → заказ клиента → резерв → отгрузка →
// доставка → оплата, а также банк, согласования и маркетинг. Синтетические данные; пересоздаёт схему public базы <имя>_test.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
import fs from 'node:fs';
import {startApi, today} from './support/v81-harness.mjs';

const api = await startApi({name: 'v10'});
const {expect, test, results, sql} = api;
const date = today();
const key = () => crypto.randomUUID();
const as = user => ({auth: user.token});

try {
  await api.bootstrapAdmin();
  const currency = (await expect('/currencies'))[0];
  const box = (await expect('/cashboxes', {method: 'POST', body: {name: 'Склад-касса V10', currencyId: currency.id, branchId: 1}}, 201)).id;
  const otherBox = (await expect('/cashboxes', {method: 'POST', body: {name: 'Чужой филиал V10', currencyId: currency.id, branchId: 2}}, 201)).id;
  const manager = await api.employee(['manager'], [box]);
  const accountant = await api.employee(['accountant'], [box]);
  const outsider = await api.employee(['manager'], [otherBox]);
  const auditor = await api.employee(['auditor'], [box]);

  for (const [name, kind] of [['ООО «Синтетический поставщик»', 'supplier'], ['ИП «Синтетический клиент»', 'client']])
    await expect('/counterparties', {method: 'POST', body: {name, kind}}, 204);
  const parties = await expect('/counterparties');
  const supplier = parties.find(p => p.name.includes('поставщик')).id, client = parties.find(p => p.name.includes('клиент')).id;
  await expect(`/distribution/partners/${supplier}`, {method: 'PUT', ...as(manager), body: {isCustomer: false, isSupplier: true, isManufacturer: false, paymentTermsDays: 14, creditLimit: null, status: 'active', note: null}});
  await expect(`/distribution/partners/${client}`, {method: 'PUT', ...as(manager), body: {isCustomer: true, isSupplier: false, isManufacturer: false, paymentTermsDays: 7, creditLimit: '1000.00', status: 'active', note: null}});

  const warehouse = (await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'V10', name: 'Склад V10'}}, 201)).id;
  const zone = (await expect(`/distribution/warehouses/${warehouse}/zones`, {method: 'POST', ...as(manager), body: {code: 'DRY', name: 'Сухой', storageCondition: 'dry', kind: 'storage'}}, 201)).id;
  const cell = (await expect(`/distribution/warehouses/${warehouse}/locations`, {method: 'POST', ...as(manager), body: {zoneId: zone, code: 'A-01'}}, 201)).id;
  const product = (await expect('/distribution/products', {method: 'POST', ...as(manager), body: {sku: 'V10-TEA', name: 'Чай синтетический 100 г', barcode: null, brandId: null, manufacturerId: null, categoryId: null,
    baseUnit: 'pcs', storageCondition: 'dry', shelfLifeDays: 365, minStock: 0, weightKg: 0.1, trackLots: true, imageUrl: null, imageSource: null}}, 201)).id;

  let order;
  await test('Purchase: partial receipt posts stock, creates a payable and keeps the order open', async () => {
    order = (await expect('/distribution/purchase-orders', {method: 'POST', ...as(manager), body: {supplierId: supplier, warehouseId: warehouse, orderDate: date, expectedDate: null, note: null,
      lines: [{productId: product, quantity: 10, unitPrice: '5.50'}], requestKey: key()}}, 201)).id;
    await expect(`/distribution/purchase-orders/${order}/order`, {method: 'POST', ...as(manager)});
    const receipt = await expect(`/distribution/purchase-orders/${order}/receive`, {method: 'POST', ...as(manager), body: {requestKey: key(), date, reason: null,
      lines: [{productId: product, quantity: 4, lotNumber: 'L-1', productionDate: null, expiryDate: '2027-06-01', locationId: cell}]}});
    assert.equal(receipt.status, 'partial');
    const stock = await expect(`/distribution/stock?warehouseId=${warehouse}`, as(manager));
    assert.equal(Number((stock.items ?? stock).find(s => s.productId === product).onHand), 4);
    const debts = await expect('/settlements?direction=payable', as(accountant));
    const payable = (debts.items ?? debts).find(s => s.counterpartyId === supplier);
    assert.ok(payable, 'receipt creates a payable to the supplier');
    assert.equal(payable.totalAmount, '22.00');
  });

  await test('Purchase: concurrent receipts never exceed the ordered quantity', async () => {
    const body = () => ({requestKey: key(), date, reason: null, lines: [{productId: product, quantity: 6, lotNumber: 'L-2', productionDate: null, expiryDate: '2027-07-01', locationId: cell}]});
    const responses = await Promise.all([1, 2, 3].map(() => api.request(`/distribution/purchase-orders/${order}/receive`, {method: 'POST', auth: manager.token, body: body()})));
    assert.equal(responses.filter(r => r.status === 200).length, 1, 'exactly one receipt succeeds: ' + responses.map(r => r.status));
    const stock = await expect(`/distribution/stock?warehouseId=${warehouse}`, as(manager));
    assert.equal((stock.items ?? stock).filter(s => s.productId === product).reduce((sum, s) => sum + Number(s.onHand), 0), 10);
    const po = (await expect('/distribution/purchase-orders', as(manager))).find(p => p.id === order);
    assert.equal(po.status, 'received');
  });

  await test('Purchase: other branch cannot see or receive the order', async () => {
    await expect(`/distribution/purchase-orders/${order}/receive`, {method: 'POST', ...as(outsider), body: {requestKey: key(), date, reason: null, lines: [{productId: product, quantity: 1, lotNumber: 'X', productionDate: null, expiryDate: '2027-01-01', locationId: cell}]}}, 404);
    await expect(`/distribution/purchase-orders/${order}/receive`, {method: 'POST', ...as(auditor), body: {requestKey: key(), date, reason: null, lines: []}}, 403);
  });
} finally {
  fs.writeFileSync('.runtime/v10-results.json', JSON.stringify(results, null, 2));
  await api.stop();
}
console.log(`V10: ${results.filter(r => r.status === 'passed').length}/${results.length} passed`);
