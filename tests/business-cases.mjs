// Сценарии ООО «Фаиза»: деньги торговых представителей, возврат долга при сторно, цельность переводов.
import assert from 'node:assert/strict';
import crypto from 'node:crypto';

export async function runBusinessCases({test, request, ok, date, box, income, suffix}) {
  const balance = async () => Number((await ok(`/cashboxes/${box}/balance`)).balance);
  const post = row => ok(`/operations/${row.id}/post`, {method: 'POST', body: {expectedVersion: row.version}});
  const name = 'Торговая точка ' + suffix;
  await ok('/counterparties', {method: 'POST', body: {name, kind: 'client'}});
  const party = (await ok('/counterparties?q=' + encodeURIComponent(name)))[0];

  await test('Accepting a representative receipt posts one income document and raises the balance once', async () => {
    const person = await ok('/users', {method: 'POST', body: {login: 'rep' + suffix, password: crypto.randomBytes(14).toString('hex') + 'Aa1', fullName: 'Представитель', roles: ['manager']}});
    const people = await ok('/representatives');
    assert.deepEqual(Object.keys(people.find(x => x.id === person.id)).sort(), ['fullName', 'id']);
    const body = {representativeId: person.id, counterpartyId: party.id, basisType: 'order', basisReference: 'ЗАКАЗ-1', amount: '12.50', cashboxId: box, requestKey: crypto.randomUUID()};
    const receipt = await ok('/representative-receipts', {method: 'POST', body});
    assert.equal((await ok('/representative-receipts', {method: 'POST', body})).id, receipt.id);
    assert.equal((await request('/representative-receipts', {method: 'POST', body: {...body, amount: '13.00'}})).status, 409);
    assert.equal((await request('/representative-receipts', {method: 'POST', body: {...body, amount: '1.001', requestKey: crypto.randomUUID()}})).status, 400);
    const before = await balance(), accept = `/representative-receipts/${receipt.id}/accept`;
    assert.equal((await request(accept, {method: 'POST'})).status, 409);
    await ok(`/representative-receipts/${receipt.id}/handover`, {method: 'POST'});
    assert.equal(await balance(), before);
    const statuses = (await Promise.all([1, 2].map(() => request(accept, {method: 'POST'})))).map(r => r.status).sort();
    assert.deepEqual(statuses, [200, 409]);
    assert.equal((await balance()).toFixed(2), (before + 12.5).toFixed(2));
    const saved = (await ok('/representative-receipts')).find(x => x.id === receipt.id);
    assert.equal(saved.status, 'accepted');
    assert.match(saved.documentNumber, /^ПКО-/);
    assert.equal((await ok('/operations/' + saved.operationId)).amount, '12.50');
  });

  await test('An employee cannot accept money they collected themselves', async () => {
    const me = await ok('/auth/me'), before = await balance();
    const receipt = await ok('/representative-receipts', {method: 'POST', body: {representativeId: me.id, counterpartyId: party.id, basisType: 'manual', basisReference: 'САМ', amount: '1.00', cashboxId: box, requestKey: crypto.randomUUID()}});
    await ok(`/representative-receipts/${receipt.id}/handover`, {method: 'POST'});
    assert.equal((await request(`/representative-receipts/${receipt.id}/accept`, {method: 'POST'})).status, 403);
    assert.equal(await balance(), before);
  });

  await test('Reversing a payment reopens the debt and blocks reuse of the document', async () => {
    const debt = await ok('/settlements', {method: 'POST', body: {counterpartyId: party.id, direction: 'receivable', basisType: 'order', basisReference: 'СТОРНО-' + suffix, totalAmount: '9.00', dueDate: date}});
    const find = async () => (await ok('/settlements?counterpartyId=' + party.id)).find(x => x.id === debt.id);
    const payment = await ok('/operations', {method: 'POST', body: {cashboxId: box, date, type: 'income', amount: '9.00', description: 'Оплата долга', categoryId: income, counterpartyId: party.id, documentTypeId: null, requestKey: crypto.randomUUID()}});
    await post(payment);
    const allocate = () => request(`/settlements/${debt.id}/allocate`, {method: 'POST', body: {operationId: payment.id, amount: '9.00'}});
    assert.equal((await allocate()).status, 200);
    assert.equal((await find()).status, 'paid');
    const reversal = await ok(`/operations/${payment.id}/reversals`, {method: 'POST', body: {reason: 'Ошибочный платёж', date}});
    assert.equal((await find()).status, 'paid');
    await post(reversal);
    const reopened = await find();
    assert.equal(reopened.status, 'open');
    assert.equal(reopened.remaining, '9.00');
    assert.deepEqual(await ok(`/settlements/${debt.id}/history`), []);
    assert.equal((await allocate()).status, 409);
    assert.ok((await ok('/audit?action=settlement_payment_released')).items.length);
  });

  await test('One side of a transfer cannot be reversed separately', async () => {
    const transfer = (await ok(`/transfers?cashboxId=${box}`)).items[0];
    for (const id of [transfer.sourceOperationId, transfer.targetOperationId])
      assert.equal((await request(`/operations/${id}/reversals`, {method: 'POST', body: {reason: 'Проверка', date}})).status, 409);
  });
}
