// Критические правила: единый остаток, начальный остаток, смены, идемпотентность, изоляция филиалов.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';

export async function runP0Cases({test, request, ok, date, income, expense, suffix, currencies}) {
  const day = shift => new Date(Date.parse(date + 'T00:00:00Z') + shift * 86400000).toISOString().slice(0, 10);
  const makeBox = async (code, branchId = 1) => (await ok('/cashboxes', {method: 'POST', body: {code: code + suffix, name: code, currencyId: currencies[0].id, branchId}})).id;
  const status = async (path, body, method = 'POST', auth) => (await request(path, {method, body, ...(auth ? {auth, cookies: null} : {})})).status;
  const post = async (cashboxId, type, amount, on = date) => {
    const row = await ok('/operations', {method: 'POST', body: {cashboxId, date: on, type, amount, description: 'P0 ' + type, categoryId: type === 'income' ? income : expense, counterpartyId: null, documentTypeId: null, requestKey: crypto.randomUUID()}});
    return ok(`/operations/${row.id}/post`, {method: 'POST', body: {expectedVersion: row.version}});
  };
  const auditHas = async (action, id) => (await ok('/audit?action=' + action)).items.some(x => id === undefined || x.entityId === id);
  const employee = async (role, boxes) => {
    const login = role + crypto.randomUUID().slice(0, 8), password = crypto.randomBytes(14).toString('hex') + 'Aa1';
    const user = await ok('/users', {method: 'POST', body: {login, password, fullName: 'P0 ' + role, roles: [role], mustChangePassword: false}});
    for (const cashboxId of boxes) assert.equal(await status('/access', {userId: user.id, cashboxId}), 204);
    const response = await request('/auth/login', {method: 'POST', body: {login, password}, auth: null, cookies: null});
    assert.equal(response.status, 200);
    return {id: user.id, token: (await response.json()).accessToken};
  };

  let box, shift;
  await test('Opening balance is set once, by an administrator only, and is audited', async () => {
    box = await makeBox('P0A');
    const path = `/cashboxes/${box}/opening`;
    for (const body of [{date, amount: '-1'}, {date, amount: '1.001'}, {date: day(2), amount: '1'}]) assert.equal(await status(path, body, 'PUT'), 400);
    const accountant = await employee('accountant', [box]);
    assert.equal(await status(path, {date: day(-2), amount: '1.00'}, 'PUT', accountant.token), 403);
    await ok(path, {method: 'PUT', body: {date: day(-2), amount: '1000.00'}});
    assert.deepEqual(await ok(path), {cashboxId: box, date: day(-2), amount: '1000.00', basis: null, locked: true});
    assert.equal(await status(path, {date: day(-2), amount: '900.00'}, 'PUT'), 409);
    assert.ok(await auditHas('cashbox_opening_set', box));
  });

  await test('Shift opening and closing amounts are checked and audited', async () => {
    const open = {cashboxId: box, date: day(-1), openingBalance: '999.99'};
    const wrong = await request('/shifts/open', {method: 'POST', body: open});
    assert.equal(wrong.status, 409);
    assert.equal((await wrong.json()).expected, '1000.00');
    assert.equal(await status('/shifts/open', {...open, openingBalance: '1000.001'}), 400);
    shift = await ok('/shifts/open', {method: 'POST', body: {...open, openingBalance: '1000.00'}});
    assert.equal(await status(`/cashboxes/${box}/opening`, {date: day(-2), amount: '1.00'}, 'PUT'), 409);
    await post(box, 'income', '200.50', day(-1));
    await post(box, 'expense', '50.25', day(-1));
    const mismatch = await request(`/shifts/${shift.id}/close`, {method: 'POST', body: {closingBalance: '1150.00'}});
    assert.equal(mismatch.status, 409);
    assert.equal((await mismatch.json()).difference, '-0.25');
    const closed = await ok(`/shifts/${shift.id}/close`, {method: 'POST', body: {closingBalance: '1150.00', note: 'Недостача при пересчёте'}});
    assert.equal(closed.closingDifference, '-0.25');
    assert.equal(closed.closingNote, 'Недостача при пересчёте');
    assert.equal(await status(`/shifts/${shift.id}/close`, {closingBalance: '1150.25'}), 409);
    assert.ok(await auditHas('shift_opened', shift.id) && await auditHas('shift_closed', shift.id));
  });

  await test('Every channel reports the same closing balance around the opening date', async () => {
    for (const from of [day(-3), day(-2), day(-1), date]) {
      const q = `cashboxId=${box}&from=${from}&to=${date}`;
      const expected = (await ok(`/cashboxes/${box}/balance?date=${date}`)).balance;
      assert.equal(expected, '1150.25');
      const [summary, book, dashboard] = await Promise.all([ok('/summary?' + q), ok('/reports/cashbook?' + q), ok('/dashboard?' + q)]);
      assert.equal(summary.closing, expected, 'summary from ' + from);
      assert.equal(book.closing, expected, 'cashbook from ' + from);
      assert.equal(dashboard.totalBalance, expected);
      assert.equal(dashboard.balanceTrend.at(-1).balance, expected);
      assert.equal(summary.opening, book.opening);
      if (book.items.length) assert.equal(book.items.at(-1).balance, expected);
      const csv = (await (await request('/reports/cash.csv?' + q)).text()).trim().split('\r\n').at(-1);
      assert.ok(csv.endsWith(';' + expected), `csv from ${from}: ${csv}`);
      for (const path of ['/reports/cash.pdf?' + q, `/reports/branch.pdf?branchId=1&from=${from}&to=${date}`]) assert.equal((await request(path)).status, 200);
    }
  });

  await test('Shift report and every CSV and PDF export agree with the documents', async () => {
    const report = await ok(`/reports/shifts?cashboxId=${box}&from=${day(-3)}&to=${date}`);
    assert.equal(report.total, 1);
    const row = report.items[0];
    assert.deepEqual([row.opening, row.income, row.expense, row.expected, row.actual, row.difference], ['1000.00', '200.50', '50.25', '1150.25', '1150.00', '-0.25']);
    const period = `from=${day(-3)}&to=${date}`;
    for (const path of [`shifts.{}?cashboxId=${box}&${period}`, `branch.{}?branchId=1&${period}`, `transfers.{}?${period}`, 'settlements.{}', `representatives.{}?${period}`])
      for (const format of ['csv', 'pdf']) {
        const response = await request('/reports/' + path.replace('{}', format));
        assert.equal(response.status, 200, path + format);
        const bytes = Buffer.from(await response.arrayBuffer());
        if (format === 'pdf') assert.equal(bytes.subarray(0, 4).toString(), '%PDF');
        else assert.equal(bytes.subarray(0, 3).toString('hex'), 'efbbbf');
      }
  });

  await test('Request keys belong to their author and responses never disclose them', async () => {
    const name = 'P0 точка ' + suffix;
    await ok('/counterparties', {method: 'POST', body: {name, kind: 'client'}});
    const party = (await ok('/counterparties?q=' + encodeURIComponent(name)))[0];
    const supplierName = 'P0 поставщик ' + suffix;
    await ok('/counterparties', {method: 'POST', body: {name: supplierName, kind: 'supplier'}});
    const supplier = (await ok('/counterparties?q=' + encodeURIComponent(supplierName)))[0];
    const manager = await employee('manager', [box]);
    const body = {representativeId: manager.id, counterpartyId: party.id, basisType: 'order', basisReference: 'P0', amount: '5.00', cashboxId: box, requestKey: crypto.randomUUID()};
    const mine = await ok('/representative-receipts', {method: 'POST', body});
    assert.ok(!('requestKey' in mine));
    const theirs = await request('/representative-receipts', {method: 'POST', body, auth: manager.token, cookies: null});
    assert.equal(theirs.status, 201);
    assert.notEqual((await theirs.json()).id, mine.id);
    assert.equal(await status('/representative-receipts', {...body, counterpartyId: supplier.id, requestKey: crypto.randomUUID()}), 400);
    assert.equal(await status(`/representative-receipts/${mine.id}/cancel`, {reason: ''}), 400);
    assert.equal(await status(`/representative-receipts/${mine.id}/cancel`, {reason: 'Ошибка ввода'}), 200);
    assert.equal(await status(`/representative-receipts/${mine.id}/handover`), 409);

    const debt = {counterpartyId: party.id, direction: 'receivable', basisType: 'order', basisReference: 'P0-' + suffix, totalAmount: '10.00', dueDate: date, branchId: 1, responsibleId: manager.id, requestKey: crypto.randomUUID()};
    const first = await ok('/settlements', {method: 'POST', body: debt});
    assert.equal((await ok('/settlements', {method: 'POST', body: debt})).id, first.id);
    assert.equal(await status('/settlements', {...debt, totalAmount: '11.00'}), 409);
    assert.equal((await ok('/settlements?responsibleId=' + manager.id))[0].responsible, 'P0 manager');
    assert.equal(await status(`/settlements/${first.id}/responsible`, {responsibleId: null}, 'PUT'), 204);
    assert.equal(await status(`/settlements/${first.id}/cancel`, {reason: 'Дубль заказа'}), 204);
    assert.equal(await status(`/settlements/${first.id}/cancel`, {reason: 'Дубль заказа'}), 409);
    assert.ok(!(await ok('/settlements?counterpartyId=' + party.id)).some(x => x.id === first.id));
    assert.ok(await auditHas('settlement_cancelled', first.id));
  });

  await test('Employees see only branches, cashboxes and debts assigned to them', async () => {
    const foreign = await makeBox('P0B', 2), outsider = await employee('accountant', [foreign]);
    const read = async path => {const r = await request(path, {auth: outsider.token, cookies: null}); return {status: r.status, data: r.ok ? await r.json() : null};};
    const party = (await ok('/counterparties?q=' + encodeURIComponent('P0 точка ' + suffix)))[0];
    const debt = await ok('/settlements', {method: 'POST', body: {counterpartyId: party.id, direction: 'receivable', basisType: 'order', basisReference: 'HIDDEN', totalAmount: '3.00', dueDate: date, branchId: 1}});
    assert.deepEqual((await read('/branches')).data.map(x => x.id), [2]);
    const boxes = (await read('/cashboxes')).data;
    assert.deepEqual(boxes.map(x => [x.id, x.branchId]), [[foreign, 2]]);
    assert.ok(!(await read('/settlements')).data.some(x => x.id === debt.id));
    assert.equal((await read(`/settlements/${debt.id}/history`)).status, 404);
    assert.equal(await status(`/settlements/${debt.id}/cancel`, {reason: 'Чужой долг'}, 'POST', outsider.token), 404);
    assert.equal(await status(`/cashboxes/${box}/opening`, {date, amount: '1'}, 'PUT', outsider.token), 403);
    assert.equal((await read(`/cashboxes/${box}/balance`)).status, 403);
    // Журнал: чужие кассы, долги и документы не видны, действия в своей кассе видны.
    const visible = (await read('/audit?pageSize=100')).data.items;
    for (const [entity, id] of [['cashbox', box], ['Cashbox', box], ['settlement', debt.id], ['shift', shift.id]]) assert.ok(!visible.some(x => x.entity === entity && x.entityId === id), 'audit leaks ' + entity);
    assert.ok(!visible.some(x => x.entity === 'operation'), 'audit leaks documents');
    assert.ok(!JSON.stringify(visible).includes('HIDDEN'));
    assert.ok(visible.some(x => x.entity === 'cashbox' && x.entityId === foreign));
  });

  await test('Audit accepts bare business dates and includes the whole last day', async () => {
    const rows = await ok('/audit?from=' + date + '&to=' + date + '&action=cashbox_opening_set');
    assert.ok(rows.total > 0);
    assert.equal((await ok('/audit?from=' + day(1) + '&action=cashbox_opening_set')).total, 0);
  });
}
