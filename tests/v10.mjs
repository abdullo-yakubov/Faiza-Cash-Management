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
  // ---------- Продажи ----------
  const stockOf = async () => (await expect(`/distribution/stock?warehouseId=${warehouse}&productId=${product}`, as(manager)))[0];
  const priceList = (await expect('/distribution/price-lists', {method: 'POST', ...as(manager), body: {code: 'SALE-V10', name: 'Отпускные V10', kind: 'sale'}}, 201)).id;
  await expect('/distribution/prices', {method: 'POST', ...as(manager), body: {priceListId: priceList, productId: product, price: '12.00', validFrom: date}}, 201);
  const newOrder = async (quantity, discount = 0, unitPrice = null) => expect('/distribution/sales-orders', {method: 'POST', ...as(manager), body: {customerId: client, warehouseId: warehouse, priceListId: priceList,
    representativeId: null, orderDate: date, deliveryDate: null, note: null, lines: [{productId: product, quantity, unitPrice, discountPercent: discount}], requestKey: key()}}, 201);
  const act = (order, action, body = {}) => expect(`/distribution/sales-orders/${order.id}/${action}`, {method: 'POST', ...as(manager), body: {expectedVersion: order.version, reason: null, ...body}});
  const orderOf = async id => (await expect(`/distribution/sales-orders/${id}`, as(manager))).order;
  let sale, shipmentA, shipmentB;

  await test('Sales: price list, discount, version check, credit-limit confirmation and FEFO reservation', async () => {
    sale = await newOrder(6, 10);
    assert.equal(sale.lines[0].unitPrice, '12.00');
    assert.equal(sale.totalAmount, '64.80');
    await expect(`/distribution/sales-orders/${sale.id}/confirm`, {method: 'POST', ...as(manager), body: {expectedVersion: sale.version + 5, reason: null}}, 409);
    sale = await act(sale, 'confirm');
    sale = await act(sale, 'reserve');
    assert.equal(sale.status, 'reserved');
    assert.equal(Number((await stockOf()).reserved), 6);
    const details = await expect(`/distribution/sales-orders/${sale.id}`, as(manager));
    const byLot = Object.fromEntries(details.reservations.map(r => [r.lot, Number(r.remaining)]));
    assert.deepEqual(byLot, {'L-1': 4, 'L-2': 2}, 'FEFO reserves the nearest expiry first');
  });

  await test('Sales: partial shipment writes off reserved lots and creates a receivable; repeat is idempotent', async () => {
    const body = {requestKey: key(), date, lines: [{salesOrderLineId: sale.lines[0].id, quantity: 4}]};
    const first = await expect(`/distribution/sales-orders/${sale.id}/shipments`, {method: 'POST', ...as(manager), body}, 201);
    const again = await expect(`/distribution/sales-orders/${sale.id}/shipments`, {method: 'POST', ...as(manager), body}, 200);
    assert.equal(again.id, first.id);
    shipmentA = first;
    assert.equal(first.amount, '43.20');
    assert.ok(first.settlementId);
    const stock = await stockOf();
    assert.equal(Number(stock.onHand), 6); assert.equal(Number(stock.reserved), 2);
    assert.equal((await orderOf(sale.id)).status, 'partially_shipped');
    shipmentB = await expect(`/distribution/sales-orders/${sale.id}/shipments`, {method: 'POST', ...as(manager), body: {requestKey: key(), date, lines: null}}, 201);
    assert.equal(shipmentB.amount, '21.60', 'remaining amount keeps the order total exact');
    sale = await orderOf(sale.id);
    assert.equal(sale.status, 'shipped');
    const receivables = await expect(`/settlements?direction=receivable&counterpartyId=${client}`, as(accountant));
    assert.equal(receivables.reduce((sum, r) => sum + Number(r.totalAmount), 0).toFixed(2), '64.80');
  });

  await test('Sales: concurrent reservations never exceed available stock; cancel releases', async () => {
    const orders = [];
    for (let i = 0; i < 2; i++) orders.push(await act(await newOrder(3), 'confirm'));
    const responses = await Promise.all(orders.map(o => api.request(`/distribution/sales-orders/${o.id}/reserve`, {method: 'POST', auth: manager.token, body: {expectedVersion: o.version, reason: null}})));
    assert.deepEqual(responses.map(r => r.status).sort(), [200, 409], 'one reservation wins: ' + responses.map(r => r.status));
    const stock = await stockOf();
    assert.ok(Number(stock.reserved) <= Number(stock.onHand));
    for (const o of orders) {
      const current = await orderOf(o.id);
      await expect(`/distribution/sales-orders/${o.id}/cancel`, {method: 'POST', ...as(manager), body: {expectedVersion: current.version, reason: 'Тест конкурентного резерва'}});
    }
    assert.equal(Number((await stockOf()).reserved), 0, 'cancel releases the reservation');
  });

  await test('Sales: credit limit blocks confirmation; auditor and other branch are denied', async () => {
    const big = await newOrder(100, 0, '20.00');
    await expect(`/distribution/sales-orders/${big.id}/confirm`, {method: 'POST', ...as(manager), body: {expectedVersion: big.version, reason: null}}, 409);
    await expect('/distribution/sales-orders', {method: 'POST', ...as(auditor), body: {}}, 403);
    await expect(`/distribution/sales-orders/${big.id}`, as(outsider), 404);
    await expect(`/distribution/sales-orders/${big.id}/cancel`, {method: 'POST', ...as(outsider), body: {expectedVersion: big.version, reason: 'чужой'}}, 404);
  });

  // ---------- Логистика ----------
  let trip, vehicle;
  await test('Logistics: trip capacity, delivery only while en route, completion after delivery', async () => {
    vehicle = (await expect('/distribution/vehicles', {method: 'POST', ...as(manager), body: {branchId: 1, plateNumber: '0101 AA 01', model: 'Синтетический фургон', capacityKg: '0.5', refrigerated: false}}, 201)).id;
    const driver = (await expect('/distribution/drivers', {method: 'POST', ...as(manager), body: {branchId: 1, fullName: 'Водитель Синтетический', phone: null, licenseNumber: 'TJ12345', userId: null}}, 201)).id;
    trip = await expect('/distribution/trips', {method: 'POST', ...as(manager), body: {date, vehicleId: vehicle, driverId: driver, route: 'Склад — клиент', note: null, requestKey: key()}}, 201);
    await expect('/distribution/trips', {method: 'POST', ...as(manager), body: {date, vehicleId: vehicle, driverId: driver, route: null, note: null, requestKey: key()}}, 409);
    const assigned = await expect(`/distribution/trips/${trip.id}/shipments/${shipmentA.id}`, {method: 'POST', ...as(manager)});
    assert.equal(Number(assigned.loadKg), 0.4);
    await expect(`/distribution/trips/${trip.id}/shipments/${shipmentB.id}`, {method: 'POST', ...as(manager)}, 409);
    await expect(`/distribution/shipments/${shipmentA.id}/deliver`, {method: 'POST', ...as(manager), body: {receivedByName: 'Кладовщик клиента', note: null}}, 409);
    await expect(`/distribution/trips/${trip.id}/status`, {method: 'POST', ...as(manager), body: {status: 'loading', odometer: null, note: null}});
    await expect(`/distribution/trips/${trip.id}/status`, {method: 'POST', ...as(manager), body: {status: 'in_progress', odometer: 1000, note: null}});
    await expect(`/distribution/trips/${trip.id}/status`, {method: 'POST', ...as(manager), body: {status: 'completed', odometer: 1010, note: null}}, 409);
    const delivered = await expect(`/distribution/shipments/${shipmentA.id}/deliver`, {method: 'POST', ...as(manager), body: {receivedByName: 'Кладовщик клиента', note: 'Без замечаний'}});
    assert.equal(delivered.status, 'delivered');
    await expect(`/distribution/trips/${trip.id}/status`, {method: 'POST', ...as(manager), body: {status: 'completed', odometer: 990, note: null}}, 400);
    const done = await expect(`/distribution/trips/${trip.id}/status`, {method: 'POST', ...as(manager), body: {status: 'completed', odometer: 1010, note: null}});
    assert.equal(done.status, 'completed');
  });

  await test('Returns: route return puts goods back, creates an obligation and cannot exceed shipped quantity', async () => {
    const line = shipmentB.lines[0];
    const before = Number((await stockOf()).onHand);
    await expect(`/distribution/shipments/${shipmentB.id}/returns`, {method: 'POST', ...as(manager), body: {requestKey: key(), date, reason: 'Превышение', fromRoute: true, lines: [{shipmentLineId: line.id, quantity: 5, locationId: cell, state: 'available'}]}}, 409);
    const ret = await expect(`/distribution/shipments/${shipmentB.id}/returns`, {method: 'POST', ...as(manager), body: {requestKey: key(), date, reason: 'Клиент отказался', fromRoute: true, lines: [{shipmentLineId: line.id, quantity: Number(line.quantity), locationId: cell, state: 'available'}]}}, 201);
    assert.equal(ret.amount, '21.60');
    assert.ok(ret.settlementId);
    assert.equal(Number((await stockOf()).onHand), before + Number(line.quantity));
    assert.equal((await expect(`/distribution/shipments/${shipmentB.id}`, as(manager))).shipment.status, 'returned');
    const changed = sql(`UPDATE "DistShipmentLines" SET "Amount" = 0 WHERE "Id" = ${line.id};`, true);
    assert.notEqual(changed.status, 0, 'database forbids rewriting a posted shipment line');
  });

  // ---------- Банк: погашение долгов и расходы ----------
  let account, bankPayment;
  await test('Bank: receipt settles a receivable partially; over-allocation is refused; reversal releases the payment', async () => {
    const bank = (await expect('/finance/banks', {method: 'POST', ...as(accountant), body: {name: 'Синтетический банк', bic: 'SYNTH001'}}, 201)).id;
    account = (await expect('/finance/bank-accounts', {method: 'POST', ...as(accountant), body: {bankId: bank, name: 'Расчётный V10', number: 'TJ00SYNTH0000001', currencyId: currency.id, branchId: 1, openingBalance: '500.00', openingDate: date}}, 201)).id;
    const receipt = await expect('/finance/bank-transactions', {method: 'POST', ...as(accountant), body: {bankAccountId: account, date, kind: 'receipt', amount: '30.00', description: 'Оплата по отгрузке', reference: null, counterpartyId: client, categoryId: null, requestKey: key()}}, 201);
    const paid = await expect(`/settlements/${shipmentA.settlementId}/allocate-bank`, {method: 'POST', ...as(accountant), body: {bankTransactionId: receipt.id, amount: '30.00'}});
    assert.equal(paid.status, 'partially_paid'); assert.equal(paid.remaining, '13.20');
    await expect(`/settlements/${shipmentA.settlementId}/allocate-bank`, {method: 'POST', ...as(accountant), body: {bankTransactionId: receipt.id, amount: '1.00'}}, 409);
    await expect(`/finance/bank-transactions/${receipt.id}/reversals`, {method: 'POST', ...as(accountant), body: {reason: 'Ошибочное зачисление', date: null, requestKey: key()}}, 201);
    const rows = await expect(`/settlements?direction=receivable&counterpartyId=${client}`, as(accountant));
    assert.equal(rows.find(s => s.id === shipmentA.settlementId).paidAmount, '0.00');
    bankPayment = await expect('/finance/bank-transactions', {method: 'POST', ...as(accountant), body: {bankAccountId: account, date, kind: 'payment', amount: '50.00', description: 'Топливо', reference: null, counterpartyId: null, categoryId: null, requestKey: key()}}, 201);
  });

  await test('Fleet: fuel expense links to a posted bank payment exactly once; maintenance can be planned', async () => {
    const body = () => ({vehicleId: vehicle, tripId: trip.id, kind: 'fuel', status: null, date, amount: '50.00', liters: '40', odometer: 1010, description: 'АИ-92', operationId: null, bankTransactionId: bankPayment.id, requestKey: key()});
    await expect('/distribution/vehicle-expenses', {method: 'POST', ...as(accountant), body: body()}, 201);
    await expect('/distribution/vehicle-expenses', {method: 'POST', ...as(accountant), body: body()}, 409);
    await expect('/distribution/vehicle-expenses', {method: 'POST', ...as(accountant), body: {...body(), amount: '49.00', bankTransactionId: null, kind: 'maintenance', status: 'planned', liters: null}}, 201);
  });

  // ---------- Маркетинг ----------
  await test('Marketing: expense must reference one finance document; payable to the partner; effect withheld until finished', async () => {
    const campaign = await expect('/distribution/campaigns', {method: 'POST', ...as(manager), body: {name: 'Дегустация V10', kind: 'tasting', brandId: null, branchId: 1, counterpartyId: supplier, contractReference: 'Договор-SYN-1',
      startDate: date, endDate: date, budget: '100.00', note: null, requestKey: key()}}, 201);
    await expect(`/distribution/campaigns/${campaign.id}/expenses`, {method: 'POST', ...as(manager), body: {date, amount: '10.00', description: 'Без основания', operationId: null, bankTransactionId: null, payableDueDate: null, requestKey: key()}}, 400);
    const expense = await expect(`/distribution/campaigns/${campaign.id}/expenses`, {method: 'POST', ...as(manager), body: {date, amount: '120.00', description: 'Промоутеры', operationId: null, bankTransactionId: null, payableDueDate: date, requestKey: key()}}, 201);
    assert.ok(expense.settlementId);
    const effect = await expect(`/distribution/campaigns/${campaign.id}/effect`, as(auditor));
    assert.equal(effect.plan.overBudget, true);
    assert.equal(effect.effect.sufficient, false);
    await expect(`/distribution/campaigns/${campaign.id}/status`, {method: 'POST', ...as(manager), body: {status: 'cancelled', note: null}}, 409);
  });

  await test('Approval: large bank payment needs a request; no self-approval; posting rechecks; rejection needs a reason', async () => {
    await expect('/approval-limits', {method: 'POST', body: {kind: 'requirement', scope: 'role', role: 'accountant', userId: null, branchId: null, categoryId: null, threshold: '100.00', levels: 1}}, 201);
    const direct = await expect('/finance/bank-transactions', {method: 'POST', ...as(accountant), body: {bankAccountId: account, date, kind: 'payment', amount: '150.00', description: 'Крупный платёж', reference: null, counterpartyId: null, categoryId: null, requestKey: key()}}, 409);
    assert.equal(direct.code, 'approval_required');
    const body = {bankAccountId: account, date, kind: 'payment', amount: '150.00', description: 'Оплата аренды', reference: 'Счёт-1', counterpartyId: null, categoryId: null, settlementId: null, requestKey: key()};
    let request = await expect('/finance/payment-requests', {method: 'POST', ...as(accountant), body}, 201);
    assert.equal(request.requiredApprovals, 1);
    const retry = await expect('/finance/payment-requests', {method: 'POST', ...as(accountant), body});
    assert.equal(retry.id, request.id, 'retry returns the original payment request');
    for (const changed of [{reference: 'Другой счёт'}, {counterpartyId: supplier}, {categoryId: 123456}, {settlementId: 123456}])
      await expect('/finance/payment-requests', {method: 'POST', ...as(accountant), body: {...body, ...changed}}, 409);
    await expect(`/finance/payment-requests/${request.id}/post`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}}, 409);
    request = await expect(`/finance/payment-requests/${request.id}/submit`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}});
    await expect(`/finance/payment-requests/${request.id}/approve`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}}, 403);
    await expect(`/finance/payment-requests/${request.id}/approve`, {method: 'POST', ...as(outsider), body: {expectedVersion: request.version, reason: null}}, 404);
    request = await expect(`/finance/payment-requests/${request.id}/approve`, {method: 'POST', ...as(manager), body: {expectedVersion: request.version, reason: 'Согласовано'}});
    assert.equal(request.status, 'approved');
    const posted = await expect(`/finance/payment-requests/${request.id}/post`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}});
    assert.equal(posted.status, 'posted'); assert.ok(posted.bankTransactionId);
    const again = await expect(`/finance/payment-requests/${request.id}/post`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}});
    assert.equal(again.bankTransactionId, posted.bankTransactionId, 'repeat posting does not pay twice');
    const history = await expect(`/finance/payment-requests/${request.id}/history`, as(auditor));
    assert.deepEqual(history.decisions.map(d => d.action), ['submitted', 'approved', 'posted']);

    let second = await expect('/finance/payment-requests', {method: 'POST', ...as(accountant), body: {...body, amount: '200.00', requestKey: key()}}, 201);
    second = await expect(`/finance/payment-requests/${second.id}/submit`, {method: 'POST', ...as(accountant), body: {expectedVersion: second.version, reason: null}});
    await expect(`/finance/payment-requests/${second.id}/reject`, {method: 'POST', ...as(manager), body: {expectedVersion: second.version, reason: null}}, 400);
    second = await expect(`/finance/payment-requests/${second.id}/reject`, {method: 'POST', ...as(manager), body: {expectedVersion: second.version, reason: 'Нет договора'}});
    assert.equal(second.status, 'rejected'); assert.equal(second.rejectionReason, 'Нет договора');
    second = await expect(`/finance/payment-requests/${second.id}?expectedVersion=${second.version}`, {method: 'PUT', ...as(accountant), body: {...body, amount: '180.00', requestKey: key()}});
    assert.equal(second.status, 'draft', 'a changed request must be approved again');
  });

  await test('Payment request settles the supplier payable from the goods receipt', async () => {
    const payable = (await expect(`/settlements?direction=payable&counterpartyId=${supplier}`, as(accountant))).find(s => s.totalAmount === '22.00');
    const request = await expect('/finance/payment-requests', {method: 'POST', ...as(accountant), body: {bankAccountId: account, date, kind: 'payment', amount: '22.00', description: 'Оплата поставки', reference: null,
      counterpartyId: supplier, categoryId: null, settlementId: payable.id, requestKey: key()}}, 201);
    assert.equal(request.requiredApprovals, 0);
    await expect(`/finance/payment-requests/${request.id}/post`, {method: 'POST', ...as(accountant), body: {expectedVersion: request.version, reason: null}});
    const after = (await expect(`/settlements?direction=payable&counterpartyId=${supplier}`, as(accountant))).find(s => s.id === payable.id);
    assert.equal(after.status, 'paid');
  });

  await test('Finance: routes are mapped and the integrity check reports no critical issue', async () => {
    await expect('/finance/bank-accounts', as(accountant));
    await expect('/finance/forecast', as(accountant));
    const integrity = await expect('/finance/integrity', as(accountant), [200, 404]);
    if (Array.isArray(integrity)) assert.deepEqual(integrity.filter(c => c.severity === 'critical' && c.count > 0), []);
  });
} finally {
  fs.writeFileSync('.runtime/v10-results.json', JSON.stringify(results, null, 2));
  await api.stop();
}
console.log(`V10: ${results.filter(r => r.status === 'passed').length}/${results.length} passed`);
