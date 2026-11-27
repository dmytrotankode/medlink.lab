import test from 'node:test';
import assert from 'node:assert/strict';
import { orderWarningMessages, notifyOrderWarnings } from '../../src/utils/orderWarnings.js';

test('попередження замовлення: дублікати першими, далі стабільність / об\'єм', () => {
  const order = {
    duplicateWarnings: [{ testCode: 'GLU', orderNumber: 'L-1', message: 'Глюкоза вже є в L-1' }, { testCode: 'K', orderNumber: 'L-2' }],
    warnings: ['Стабільність біоматеріалу вичерпана — нова пробірка']
  };
  assert.deepEqual(orderWarningMessages(order), ['Глюкоза вже є в L-1', 'Дублікат: K уже є в замовленні L-2', 'Стабільність біоматеріалу вичерпана — нова пробірка']);
});

test('попередження замовлення: порожня відповідь не дає сповіщень', () => {
  assert.deepEqual(orderWarningMessages(null), []);
  assert.deepEqual(orderWarningMessages({ orderNumber: 'L-3' }), []);
  const calls = [];
  notifyOrderWarnings({ notify: o => calls.push(o) }, { warnings: ['w'] });
  assert.equal(calls.length, 1);
  assert.equal(calls[0].type, 'warning');
});
