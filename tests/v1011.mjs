// V10.1.1 — профили и фото сотрудников (A07), CRM-сегменты, Van Selling и торговое оборудование: загрузка, проверка формата по сигнатуре, удаление метаданных,
// доступ коллег, аудит. Синтетические данные; пересоздаёт схему public базы <имя>_test.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import crypto from 'node:crypto';
import {startApi} from './support/v81-harness.mjs';

const api = await startApi({name: 'v1011', extra: {}});
const {expect, test, results, sql, request} = api;
const base = 'http://127.0.0.1:5081/api';
const put = (path, token, bytes, type = 'image/webp') => fetch(base + path, {method: 'PUT', body: bytes,
  headers: {'Content-Type': type, 'X-Faiza-Request': '1', Authorization: 'Bearer ' + token}});
const get = (path, token, headers = {}) => fetch(base + path, {headers: {'X-Faiza-Request': '1', Authorization: 'Bearer ' + token, ...headers}});

// Синтетический WebP (VP8L) с блоками EXIF и XMP: сервер должен их вырезать.
function webp(width, height, extra = true) {
  const chunk = (type, data) => { const pad = data.length & 1; const b = Buffer.alloc(8 + data.length + pad); b.write(type, 0, 'ascii'); b.writeUInt32LE(data.length, 4); data.copy(b, 8); return b; };
  const vp8l = Buffer.alloc(12); vp8l[0] = 0x2f; vp8l.writeUInt32LE(((width - 1) | ((height - 1) << 14)) >>> 0, 1);
  const vp8x = Buffer.alloc(10); vp8x[0] = 0x08 | 0x04; vp8x.writeUIntLE(width - 1, 4, 3); vp8x.writeUIntLE(height - 1, 7, 3);
  const body = Buffer.concat([chunk('VP8X', vp8x), chunk('VP8L', vp8l), ...(extra ? [chunk('EXIF', Buffer.from('GPS 38.56N 68.78E Secret')), chunk('XMP ', Buffer.from('<x:xmpmeta/>'))] : [])]);
  const head = Buffer.alloc(12); head.write('RIFF', 0, 'ascii'); head.writeUInt32LE(4 + body.length, 4); head.write('WEBP', 8, 'ascii');
  return Buffer.concat([head, body]);
}

try {
  await api.bootstrapAdmin();
  const cashier = await api.employee(['cashier']);
  const colleague = await api.employee(['accountant']);

  await test('A07: profile returns own data without avatar; position and phone are self-editable', async () => {
    const profile = await expect('/profile', {auth: cashier.token});
    assert.equal(profile.login, cashier.login);
    assert.equal(profile.avatar, null);
    assert.deepEqual(profile.roles, ['cashier']);
    await expect('/profile', {method: 'PUT', auth: cashier.token, body: {position: '  Старший кассир\u0007 ', phone: '+992 (37) 221-00-00'}}, 204);
    const saved = await expect('/profile', {auth: cashier.token});
    assert.equal(saved.position, 'Старший кассир');
    assert.equal(saved.phone, '+992 (37) 221-00-00');
    assert.equal(saved.fullName, profile.fullName, 'full name is admin-managed and must not change');
    await expect('/profile', {method: 'PUT', auth: cashier.token, body: {phone: '<script>'}}, 400);
    await expect('/profile', {method: 'PUT', auth: cashier.token, body: {position: 'x'.repeat(121)}}, 400);
  });

  let version;
  await test('A07: avatar upload strips EXIF/XMP, colleagues can view it with safe headers', async () => {
    const response = await put('/profile/avatar', cashier.token, webp(256, 256));
    assert.equal(response.status, 200, await response.clone().text());
    version = (await response.json()).version;
    assert.match(version, /^[0-9a-f]{12}$/);
    assert.equal((await expect('/profile', {auth: cashier.token})).avatar.version, version);
    const image = await get(`/users/${cashier.id}/avatar`, colleague.token);
    assert.equal(image.status, 200);
    assert.equal(image.headers.get('content-type'), 'image/webp');
    assert.equal(image.headers.get('x-content-type-options'), 'nosniff');
    assert.match(image.headers.get('content-security-policy'), /default-src 'none'/);
    assert.match(image.headers.get('cache-control'), /private/);
    const bytes = Buffer.from(await image.arrayBuffer());
    assert.equal(bytes.toString('latin1').includes('EXIF'), false);
    assert.equal(bytes.toString('latin1').includes('Secret'), false);
    assert.equal(bytes.toString('latin1').includes('xmpmeta'), false);
    assert.equal(bytes[20] & 0x0c, 0, 'EXIF/XMP flags are cleared in VP8X');
    const cached = await get(`/users/${cashier.id}/avatar`, colleague.token, {'If-None-Match': image.headers.get('etag')});
    assert.equal(cached.status, 304);
  });

  await test('A07: disguised, oversized, animated and out-of-range images are rejected', async () => {
    const svg = await put('/profile/avatar', cashier.token, Buffer.from('<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>'), 'image/png');
    assert.equal(svg.status, 400);
    assert.equal((await svg.json()).detail, 'Допустимы только изображения PNG или WebP.');
    assert.equal((await put('/profile/avatar', cashier.token, Buffer.alloc(300 * 1024 + 1, 1))).status, 413);
    assert.equal((await put('/profile/avatar', cashier.token, webp(2000, 2000))).status, 400);
    const photo = fs.readFileSync('frontend/src/assets/photos/distribution-architecture.webp');
    assert.equal((await put('/profile/avatar', cashier.token, photo)).status, 400, 'a 1600×900 picture exceeds the 1024 px limit');
    assert.equal((await expect('/profile', {auth: cashier.token})).avatar.version, version, 'rejected uploads keep the previous photo');
    const anonymous = await fetch(base + `/users/${cashier.id}/avatar`);
    assert.equal(anonymous.status, 401);
  });

  await test('A07: avatar changes are audited without image bytes and can be removed', async () => {
    const actions = sql(`SELECT string_agg("Action", ',' ORDER BY "Id") FROM "AuditEvents" WHERE "UserId" = '${cashier.id}' AND "Action" IN ('profile_updated','avatar_updated','avatar_removed')`);
    assert.equal(actions, 'profile_updated,avatar_updated');
    assert.equal(sql(`SELECT count(*) FROM "AuditEvents" WHERE "Details" LIKE '%RIFF%' OR "Details" LIKE '%GPS%'`), '0');
    await expect('/profile/avatar', {method: 'DELETE', auth: cashier.token}, 204);
    assert.equal((await get(`/users/${cashier.id}/avatar`, colleague.token)).status, 404);
    assert.equal((await expect('/profile', {auth: cashier.token})).avatar, null);
    assert.equal(sql(`SELECT count(*) FROM "AuditEvents" WHERE "UserId" = '${cashier.id}' AND "Action" = 'avatar_removed'`), '1');
    const names = await expect('/audit/options', {auth: api.state.token});
    assert.ok(names.actions.some(a => a.code === 'avatar_updated' && a.name === 'Загружено фото профиля'));
  });

  await test('A07: deactivated employee photo is not served', async () => {
    assert.equal((await put('/profile/avatar', colleague.token, webp(128, 128, false))).status, 200);
    await expect(`/users/${colleague.id}`, {method: 'PATCH', body: {active: false}}, [200, 204]);
    assert.equal((await get(`/users/${colleague.id}/avatar`, cashier.token)).status, 404);
  });

  // ---------- ERP V10.1.1: CRM-сегменты, Van Selling, торговое оборудование ----------
  const currency = (await expect('/currencies'))[0];
  const box = (await expect('/cashboxes', {method: 'POST', body: {name: 'Касса V10.1.1', currencyId: currency.id, branchId: 1}}, 201)).id;
  const otherBox = (await expect('/cashboxes', {method: 'POST', body: {name: 'Касса филиала 2 V10.1.1', currencyId: currency.id, branchId: 2}}, 201)).id;
  const manager = await api.employee(['manager'], [box]);
  const marketer = await api.employee(['marketer'], [box]);
  const salesRep = await api.employee(['sales_rep'], [box]);
  const outsider = await api.employee(['manager'], [otherBox]);
  const as = user => ({auth: user.token});
  const key = () => crypto.randomUUID();
  await expect('/counterparties', {method: 'POST', body: {name: 'Магазин «Сегмент А» (синт.)', kind: 'client'}}, 204);
  const client = (await expect('/counterparties')).find(x => x.name.includes('Сегмент А')).id;
  const date = new Intl.DateTimeFormat('en-CA', {timeZone: 'Asia/Dushanbe'}).format(new Date());

  await test('CRM: partner segment, channel and region are saved, validated and summarised', async () => {
    const saved = await expect(`/distribution/partners/${client}`, {method: 'PUT', ...as(manager), body: {isCustomer: true, isSupplier: false, isManufacturer: false, paymentTermsDays: 7, creditLimit: null, status: 'active', note: null,
      segment: 'a', channel: 'traditional', region: 'Душанбе', address: 'ул. Синтетическая, 1'}});
    assert.equal(saved.segment, 'A');
    assert.equal(saved.channel, 'traditional');
    await expect(`/distribution/partners/${client}`, {method: 'PUT', ...as(manager), body: {isCustomer: true, isSupplier: false, isManufacturer: false, paymentTermsDays: 7, status: 'active', segment: 'D'}}, 400);
    await expect(`/distribution/partners/${client}`, {method: 'PUT', ...as(manager), body: {isCustomer: true, isSupplier: false, isManufacturer: false, paymentTermsDays: 7, status: 'active', channel: 'online'}}, 400);
    const list = await expect('/distribution/partners?segment=A&channel=traditional', as(marketer));
    assert.deepEqual(list.map(x => x.counterpartyId), [client]);
    assert.equal(list[0].region, 'Душанбе');
    const summary = await expect('/distribution/partners/segments', as(salesRep));
    assert.ok(summary.items.some(x => x.segment === 'A' && x.channel === 'traditional' && x.customers === 1));
  });

  let vanWarehouse, stationary, product;
  await test('Van Selling: vehicle warehouse requires a vehicle of the same branch and is unique per vehicle', async () => {
    const vehicle = (await expect('/distribution/vehicles', {method: 'POST', ...as(manager), body: {branchId: 1, plateNumber: '1011 TJ 01', model: 'Фургон (синт.)', capacityKg: '800', refrigerated: false}}, 201)).id;
    await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'VAN-X', name: 'Машина без машины', kind: 'vehicle'}}, 400);
    await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'ST-X', name: 'Склад с машиной', vehicleId: vehicle}}, 400);
    vanWarehouse = (await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'VAN-1011', name: 'Машина 1011', kind: 'vehicle', vehicleId: vehicle}}, 201)).id;
    await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'VAN-1012', name: 'Вторая', kind: 'vehicle', vehicleId: vehicle}}, 409);
    stationary = (await expect('/distribution/warehouses', {method: 'POST', ...as(manager), body: {branchId: 1, code: 'WH-1011', name: 'Склад 1011'}}, 201)).id;
    const list = await expect('/distribution/warehouses', as(manager));
    assert.equal(list.find(w => w.id === vanWarehouse).kind, 'vehicle');
    assert.equal(list.find(w => w.id === stationary).kind, 'stationary');
  });

  await test('Van Selling: sales mode must match the warehouse kind; van sale is delivered the same day', async () => {
    product = (await expect('/distribution/products', {method: 'POST', ...as(manager), body: {sku: 'V1011-TEA', name: 'Чай (синт.)', barcode: null, brandId: null, manufacturerId: null, categoryId: null,
      baseUnit: 'pcs', storageCondition: 'dry', shelfLifeDays: 365, minStock: 0, weightKg: 0.1, trackLots: true, imageUrl: null, imageSource: null}}, 201)).id;
    const order = (warehouseId, salesMode, deliveryDate = null) => ({customerId: client, warehouseId, priceListId: null, representativeId: null, orderDate: date, deliveryDate, note: null,
      lines: [{productId: product, quantity: 2, unitPrice: '10.00', discountPercent: 0}], requestKey: key(), salesMode});
    const van = await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: order(vanWarehouse, 'van_selling')}, 201);
    assert.equal(van.salesMode, 'van_selling');
    assert.equal(van.deliveryDate, date);
    const pre = await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: order(stationary, null)}, 201);
    assert.equal(pre.salesMode, 'pre_selling');
    await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: order(stationary, 'van_selling')}, 400);
    await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: order(vanWarehouse, 'pre_selling')}, 400);
    await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: order(vanWarehouse, 'teleport')}, 400);
    const repeated = order(vanWarehouse, 'van_selling');
    const first = await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: repeated}, [200, 201]);
    const again = await expect('/distribution/sales-orders', {method: 'POST', ...as(salesRep), body: repeated}, [200, 201]);
    assert.equal(again.id, first.id, 'idempotent repeat returns the saved order');
  });

  await test('Equipment: lifecycle in_stock → installed → repair → in_stock → written_off, audited and branch-scoped', async () => {
    const created = await expect('/distribution/equipment', {method: 'POST', ...as(marketer), body: {code: 'fr-1011', kind: 'fridge', model: 'Холодильник (синт.)', serialNumber: 'SN-1', branchId: 1, note: null}}, 201);
    assert.equal(created.code, 'FR-1011');
    await expect('/distribution/equipment', {method: 'POST', ...as(marketer), body: {code: 'FR-1011', kind: 'fridge', model: 'Дубль', branchId: 1}}, 409);
    await expect('/distribution/equipment', {method: 'POST', ...as(marketer), body: {code: 'X-1', kind: 'spaceship', model: 'X', branchId: 1}}, 400);
    await expect('/distribution/equipment', {method: 'POST', ...as(salesRep), body: {code: 'X-2', kind: 'rack', model: 'X', branchId: 1}}, 403);
    const move = (body, status = 200, user = marketer) => expect(`/distribution/equipment/${created.id}/move`, {method: 'POST', ...as(user), body}, status);
    await move({action: 'install', version: 1, customerId: null}, 400);
    const installed = await move({action: 'install', version: 1, customerId: client, date});
    assert.equal(installed.status, 'installed');
    await move({action: 'install', version: 1, customerId: client}, 409);
    await move({action: 'write_off', version: installed.version, reason: 'Сломан'}, 409);
    const repair = await move({action: 'repair', version: installed.version, reason: 'Не охлаждает'});
    assert.equal(repair.customerId, null);
    await move({action: 'write_off', version: repair.version}, 400);
    const back = await move({action: 'return', version: repair.version});
    const off = await move({action: 'write_off', version: back.version, reason: 'Ремонт нецелесообразен'});
    assert.equal(off.status, 'written_off');
    const visible = await expect('/distribution/equipment', as(salesRep));
    assert.ok(visible.items.some(x => x.code === 'FR-1011'));
    assert.equal((await expect('/distribution/equipment', as(outsider))).items.length, 0, 'other branch manager does not see the equipment');
    await expect(`/distribution/equipment/${created.id}/move`, {method: 'POST', ...as(outsider), body: {action: 'return', version: off.version}}, 404);
    const actions = sql(`SELECT string_agg("Action", ',' ORDER BY "Id") FROM "AuditEvents" WHERE "Entity" = 'trade_equipment' AND "EntityId" = ${created.id}`);
    assert.equal(actions, 'dist_equipment_created,dist_equipment_install,dist_equipment_repair,dist_equipment_return,dist_equipment_write_off');
  });
  await test('OpenAPI: the document lists V10.1.1 routes (profile, avatar, equipment, segments, integration events)', async () => {
    const doc = await (await fetch('http://127.0.0.1:5081/openapi/v1.json')).json();
    for (const path of ['/api/profile', '/api/profile/avatar', '/api/users/{id}/avatar', '/api/distribution/equipment', '/api/distribution/equipment/{id}/move', '/api/distribution/partners/segments', '/api/integration/v1/events'])
      assert.ok(doc.paths[path], 'missing in OpenAPI: ' + path);
  });
} finally {
  await api.stop();
  const failed = results.filter(r => r.status === 'failed').length;
  console.log(`V10.1.1: ${results.length - failed}/${results.length} passed`);
}
