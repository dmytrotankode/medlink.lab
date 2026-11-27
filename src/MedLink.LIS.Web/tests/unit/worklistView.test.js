import test from 'node:test';
import assert from 'node:assert/strict';
import { groupRowsByOrder, firstEditableRow, nextEmptyRow, serializeView, parseView } from '../../src/utils/worklistView.js';

const rows = [
  { orderTestId: 'a1', orderId: 'A', orderNumber: '1', status: 'PENDING', value: null },
  { orderTestId: 'b1', orderId: 'B', orderNumber: '2', status: 'PENDING', value: null, isCito: true },
  { orderTestId: 'a2', orderId: 'A', orderNumber: '1', status: 'VERIFIED', value: 5, flag: 'CRIT_HIGH' },
  { orderTestId: 'a3', orderId: 'A', orderNumber: '1', status: 'PENDING', value: null }
];

test('групи: термінові першими, лічильники результатів і критичних', () => {
  const g = groupRowsByOrder(rows);
  assert.deepEqual(g.map(x => x.orderId), ['B', 'A']);
  const a = g[1];
  assert.equal(a.rows.length, 3); assert.equal(a.resulted, 1); assert.equal(a.verified, 1); assert.equal(a.critical, 1);
});

test('«Ввести по черзі»: перший порожній показник, що не закритий і не заблокований', () => {
  const a = groupRowsByOrder(rows)[1];
  assert.equal(firstEditableRow(a).orderTestId, 'a1');
  assert.equal(firstEditableRow(a, r => r.orderTestId === 'a1').orderTestId, 'a3');
});

test('Tab: наступний показник після поточного; кінець списку — null', () => {
  assert.equal(nextEmptyRow(rows, 'a1').orderTestId, 'b1');
  assert.equal(nextEmptyRow(rows, 'a2').orderTestId, 'a3');
  assert.equal(nextEmptyRow(rows, 'a3'), null);
});

test('режим і фільтри: серіалізація без разових переходів, безпечний розбір', () => {
  const s = serializeView('orders', { search: 'abc', status: null, cito: true, orderId: 'X', testCode: 'Y', flag: '' });
  assert.deepEqual(s, { mode: 'orders', filters: { search: 'abc', cito: true } });
  assert.deepEqual(parseView(s), s);
  assert.deepEqual(parseView(null), { mode: 'tests', filters: {} });
  assert.equal(parseView({ mode: 'weird' }).mode, 'tests');
});
