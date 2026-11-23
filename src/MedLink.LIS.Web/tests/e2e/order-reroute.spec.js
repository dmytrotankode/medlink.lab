const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a250000-0000-4000-8000-000000000201';
const AN1 = '0a250000-0000-4000-8000-000000000011';
const AN2 = '0a250000-0000-4000-8000-000000000012';
const ORDER = {
  id: ORDER_ID, orderNumber: '2611-000201', status: 'RECEIVED', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [],
  patient: { id: 'p1', fullName: 'Маршрутна Олена', lastName: 'Маршрутна', firstName: 'Олена', gender: 'F' },
  items: [], samples: [],
  tests: [
    { id: 't1', testCode: 'HGB', testName: 'Гемоглобін', status: 'PENDING', assignedAnalyzerId: AN1, routingStatus: 'ROUTED', allowedActions: [] },
    { id: 't2', testCode: 'WBC', testName: 'Лейкоцити', status: 'PENDING', assignedAnalyzerId: AN1, routingStatus: 'ROUTED', allowedActions: [] }
  ]
};

function api () {
  return {
    [`/api/v1/lab/orders/${ORDER_ID}`]: ORDER,
    [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    '/api/v1/lab/order-tests/t1/analyzer-candidates': { orderTestId: 't1', testCode: 'HGB', movable: true, currentAnalyzerId: AN1, candidates: [{ analyzerId: AN1, name: 'Аналізатор 1', priority: 1, queue: 3, available: true, current: true }, { analyzerId: AN2, name: 'Аналізатор 2', priority: 2, queue: 0, available: true, current: false }] },
    [`/api/v1/lab/orders/${ORDER_ID}/reroute`]: { orderId: ORDER_ID, analyzerId: AN2, analyzer: 'Аналізатор 2', moved: [{ orderTestId: 't1', testCode: 'HGB' }], skipped: [] }
  };
}

test('картка замовлення: показник перенаправляється на інший прилад лише з причиною', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().endsWith(`/orders/${ORDER_ID}/reroute`)) posts.push(r.postDataJSON()); });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await page.getByTestId('rerouteTest').first().click();
  const dialog = page.getByTestId('rerouteDialog');
  await expect(dialog).toContainText('Показник: Гемоглобін');
  await dialog.getByTestId('rerouteAnalyzer').click();
  await expect(page.locator('.q-menu')).not.toContainText('Аналізатор 1');
  await page.locator('.q-menu').getByText('Аналізатор 2 · черга 0').click();
  await expect(dialog.getByTestId('rerouteSave')).toBeDisabled();
  await dialog.getByTestId('rerouteReason').fill('Велика черга');
  await dialog.getByTestId('rerouteSave').click();
  await expect(page.locator('.q-notification')).toContainText('Перенаправлено на Аналізатор 2: 1');
  expect(posts).toEqual([{ analyzerId: AN2, reason: 'Велика черга', orderTestIds: ['t1'] }]);
});

test('без права на перенаправлення кнопки перенаправлення в картці немає', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2, ResultsRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: api() });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await expect(page.locator('body')).toContainText('Гемоглобін');
  await expect(page.getByTestId('rerouteTest')).toHaveCount(0);
});
