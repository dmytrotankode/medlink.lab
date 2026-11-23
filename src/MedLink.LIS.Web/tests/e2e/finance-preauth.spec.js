const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const PA_ID = '0a272000-0000-4000-8000-000000000001';
const PATIENT_ID = '0a272000-0000-4000-8000-000000000011';
const ORDER_ID = '0a272000-0000-4000-8000-000000000021';
const ITEMS = [
  { id: 'i1', testId: 't-glu', code: 'GLU', name: 'Глюкоза', amount: 100, isApproved: false },
  { id: 'i2', testId: 't-creat', code: 'CREAT', name: 'Креатинін', amount: 80, isApproved: false },
  { id: 'i3', testId: 't-urea', code: 'UREA', name: 'Сечовина', amount: 50, isApproved: false }
];
const REQUESTED = {
  id: PA_ID, number: 'PA-2611-00001', payerId: 'p1', payerName: 'Страхова з погодженням', patientId: PATIENT_ID, patientName: 'Погоджена Олена',
  status: 'REQUESTED', isExpired: false, authorizationNumber: null, requestedAmount: 230, approvedAmount: 0, requestedAt: '2026-11-23T08:00:00Z', validTo: null, items: ITEMS
};
const APPROVED = {
  ...REQUESTED, status: 'APPROVED', authorizationNumber: 'ГЛ-77', approvedAmount: 180,
  items: ITEMS.map(i => ({ ...i, isApproved: i.code !== 'UREA' }))
};
const FULL = { rights: { hasFullRights: false, operationRights: { PreauthRead: 2, PreauthCreate: 2, PreauthApprove: 2, PreauthReject: 2, PreauthCancel: 2, PreauthApply: 2, OrdersRead: 2 } }, labRole: 'REGISTRAR' };

test('погодження страхової: часткове погодження двох послуг із трьох', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/preauths': [REQUESTED],
    [`/api/v1/lab/preauths/${PA_ID}/approve`]: APPROVED
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/approve')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance');
  await expect(page.getByTestId('financePage')).toBeVisible();
  await expect(page.getByTestId('preauthTable')).toContainText('PA-2611-00001');
  await expect(page.getByTestId('preauthTable')).toContainText('Очікує відповіді');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Фінанси');
  await page.getByRole('button', { name: 'Погоджено' }).click();
  await page.getByTestId('preauthLetter').fill('ГЛ-77');
  await page.getByText('UREA · Сечовина — 50.00 грн').click();
  await page.getByTestId('preauthApproveSave').click();
  await expect(page.locator('.q-notification')).toContainText('Погодження збережено');
  expect(posts).toEqual([{ authorizationNumber: 'ГЛ-77', validTo: null, approvedTestIds: ['t-glu', 't-creat'] }]);
});

test('погодження страхової: часткове застосування до замовлення пацієнта', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/preauths': [APPROVED],
    '/api/v1/lab/orders': { items: [{ id: ORDER_ID, orderNumber: '2611-272001', status: 'NEW', orderDatetime: '2026-11-23T09:00:00Z' }], total: 1 },
    [`/api/v1/lab/preauths/${PA_ID}/apply`]: { preauth: { ...APPROVED, orderId: ORDER_ID }, uncovered: ['UREA'] }
  } });
  const posts = [];
  const orderQueries = [];
  page.on('request', r => {
    if (r.method() === 'POST' && r.url().includes('/apply')) posts.push(r.postDataJSON());
    if (r.method() === 'GET' && new URL(r.url()).pathname === '/api/v1/lab/orders') orderQueries.push(new URL(r.url()).searchParams.get('patientId'));
  });
  await page.goto('/laboratory/finance');
  await expect(page.getByTestId('preauthTable')).toContainText('Погоджено');
  await expect(page.getByTestId('preauthTable')).toContainText('ГЛ-77');
  await expect(page.getByRole('button', { name: 'Погоджено' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Застосувати до замовлення' }).click();
  await page.locator('.q-dialog .q-select').first().click();
  await page.locator('.q-menu').getByText('2611-272001').click();
  await page.getByText('Дозволити часткове застосування').click();
  await page.getByRole('button', { name: 'Застосувати', exact: true }).click();
  await expect(page.locator('.q-notification')).toContainText('Не входять до погоджених (оплатить пацієнт): UREA');
  expect(orderQueries).toEqual([PATIENT_ID]);
  expect(posts).toEqual([{ orderId: ORDER_ID, allowPartial: true }]);
});

test('вимкнений модуль фінансів показує «Модуль вимкнено» і ховає пункт меню', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { finance: false } } });
  await page.goto('/laboratory/finance');
  const denied = page.getByTestId('accessDenied');
  await expect(denied).toBeVisible();
  await expect(denied).toContainText('Модуль вимкнено');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Фінанси');
});

test('профіль без права перегляду погоджень бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LOGISTICS_COURIER', clinic: { modules: { finance: true } } });
  await page.goto('/laboratory/finance');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Фінанси');
});
