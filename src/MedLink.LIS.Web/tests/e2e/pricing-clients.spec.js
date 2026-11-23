const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const LIST_ID = '0a275000-0000-4000-8000-000000000001';
const TEST_ID = '0a275000-0000-4000-8000-000000000011';
const CLINIC_ID = '0a275000-0000-4000-8000-000000000021';
const ARCHIVED_ID = '0a275000-0000-4000-8000-000000000022';
const ORDER_ID = '0a275000-0000-4000-8000-000000000031';
const LIST = { id: LIST_ID, code: 'PL-INS', name: 'Прайс страхової', isDefault: false, isActive: true, validFrom: '2026-01-01T00:00:00Z', validTo: null, itemsCount: 1, items: [{ id: 'i1', testId: TEST_ID, profileId: null, price: 100 }], packages: [] };
const PRICING_API = {
  '/api/v1/lab/price-lists': [LIST],
  '/api/v1/lab/payers': [{ id: 'p1', code: 'INS-1', name: 'Страхова', kind: 'INSURANCE', kindName: 'Страхова програма', coveragePct: 100, isActive: true }, { id: 'p2', code: 'INS-OLD', name: 'Стара страхова', kind: 'INSURANCE', kindName: 'Страхова програма', coveragePct: 100, isActive: false }],
  '/api/v1/lab/dictionaries/tests': { items: [{ id: TEST_ID, code: 'GLU', name: 'Глюкоза' }], total: 1 }
};
const ADMIN = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };

async function openList (page) {
  await page.goto('/laboratory/pricing');
  await page.getByRole('tab', { name: /Прайс-листи/ }).click();
  await page.getByText('Прайс страхової').click();
}

test('прайси: від’ємна ціна підсвічується і не зберігається', async ({ page }) => {
  await signedIn(page, { ...ADMIN, api: PRICING_API });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && r.url().includes('/price-lists/')) puts.push(r.postDataJSON()); });
  await openList(page);
  await page.locator('input[type="number"]').first().fill('-10');
  await expect(page.locator('body')).toContainText('Ціна не може бути від’ємною');
  await expect(page.getByTestId('savePricesBtn')).toBeDisabled();
  expect(puts).toEqual([]);
});

test('прайси: збереження цін просить підтвердження', async ({ page }) => {
  await signedIn(page, { ...ADMIN, api: { ...PRICING_API, [`/api/v1/lab/price-lists/${LIST_ID}`]: LIST } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && r.url().includes('/price-lists/')) puts.push(r.postDataJSON()); });
  await openList(page);
  await page.locator('input[type="number"]').first().fill('120');
  await page.getByTestId('savePricesBtn').click();
  await expect(page.locator('.q-dialog')).toContainText('Зберегти ціни?');
  await page.locator('.q-dialog').getByRole('button', { name: 'Зберегти' }).click();
  await expect(page.locator('.q-notification')).toContainText('Прайс збережено');
  expect(puts.length).toBe(1);
  expect(puts[0].items).toEqual({ [TEST_ID]: 120 });
});

test('прайси: вихід зі сторінки з незбереженими змінами просить підтвердження', async ({ page }) => {
  await signedIn(page, { ...ADMIN, api: PRICING_API });
  await openList(page);
  await page.locator('input[type="number"]').first().fill('130');
  await expect(page.getByTestId('priceDirtyBadge')).toBeVisible();
  await page.getByTestId('labMenuDrawer').getByText('Дашборд').click();
  await expect(page.locator('.q-dialog')).toContainText('Незбережені зміни');
  await page.locator('.q-dialog').getByRole('button', { name: 'Лишитися' }).click();
  await expect(page).toHaveURL(/\/laboratory\/pricing/);
  await page.getByTestId('labMenuDrawer').getByText('Дашборд').click();
  await page.locator('.q-dialog').getByRole('button', { name: 'Вийти без збереження' }).click();
  await expect(page).toHaveURL(/\/laboratory\/dashboard/);
});

test('прайси: архівні платники приховані, видалення питає підтвердження', async ({ page }) => {
  await signedIn(page, { ...ADMIN, api: { ...PRICING_API, '/api/v1/lab/payers/p1': { id: 'p1', deleted: false, deactivated: true, message: 'Запис використовується (2) — переведено в архів' } } });
  const deletes = [];
  page.on('request', r => { if (r.method() === 'DELETE') deletes.push(new URL(r.url()).pathname); });
  await page.goto('/laboratory/pricing');
  await expect(page.locator('body')).toContainText('Страхова');
  await expect(page.locator('body')).not.toContainText('Стара страхова');
  await page.getByTestId('payerArchiveToggle').click();
  await expect(page.locator('body')).toContainText('Стара страхова');
  await page.getByTestId('payerDelete-INS-1').click();
  await page.locator('.q-dialog').getByRole('button', { name: 'Підтвердити' }).click();
  await expect(page.locator('.q-notification')).toContainText('переведено в архів');
  expect(deletes).toEqual(['/api/v1/lab/payers/p1']);
});

test('прайси: профіль без прав довідника бачить неактивні кнопки', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: PRICING_API });
  await page.goto('/laboratory/pricing');
  await expect(page.getByTestId('payerCreate')).toBeDisabled();
  await expect(page.getByTestId('payerDelete-INS-1')).toBeDisabled();
});

test('клієнти: додавання клініки, архівні приховані, зразок реєстру, акт без направлень неактивний', async ({ page }) => {
  await signedIn(page, { ...ADMIN, api: {
    '/api/v1/lab/clients': [
      { id: CLINIC_ID, code: 'CL-1', name: 'Клініка Здоров’я', organizationName: 'ТОВ Здоров’я', edrpou: '12345678', orders: 0, openOrders: 0, notInvoiced: 0, isActive: true },
      { id: ARCHIVED_ID, code: 'CL-OLD', name: 'Стара клініка', orders: 0, openOrders: 0, notInvoiced: 0, isActive: false }
    ],
    [`/api/v1/lab/clients/${CLINIC_ID}/orders`]: { items: [], total: 0 },
    [`/api/v1/lab/payers/${CLINIC_ID}/invoices`]: [],
    '/api/v1/lab/price-lists': [LIST]
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/clients') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/clients');
  await expect(page.locator('body')).toContainText('Клініка Здоров’я');
  await expect(page.locator('body')).not.toContainText('Стара клініка');
  await page.getByTestId('clientArchiveToggle').click();
  await expect(page.locator('body')).toContainText('Стара клініка');
  await expect(page.getByTestId('clientAct')).toBeDisabled();
  const download = page.waitForEvent('download');
  await page.getByTestId('registrySample').click();
  expect((await download).suggestedFilename()).toBe('зразок_реєстру_клініки.csv');
  await page.getByTestId('clientCreate').click();
  await page.getByTestId('cf-code').fill('CL-2');
  await page.getByTestId('cf-name').fill('Нова клініка');
  await page.getByTestId('clientSave').click();
  await expect(page.locator('.q-notification')).toContainText('Клініку додано');
  expect(posts).toEqual([{ code: 'CL-2', name: 'Нова клініка', isActive: true }]);
});

test('картка замовлення: кнопки оплати видно лише з правом прийому оплати', async ({ page }) => {
  const order = { id: ORDER_ID, orderNumber: '2611-275001', status: 'NEW', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [], patient: { id: 'p1', fullName: 'Платна Олена', lastName: 'Платна', firstName: 'Олена', gender: 'F' }, tests: [], samples: [] };
  const billing = { id: ORDER_ID, payerId: 'p1', payerName: 'Страхова', payerKind: 'INSURANCE', total: 100, payerAmount: 80, patientAmount: 20, paidAmount: 0, due: 20, refundDue: 0, charges: [], payments: [], invoices: [] };
  const api = { [`/api/v1/lab/orders/${ORDER_ID}`]: order, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [], [`/api/v1/lab/orders/${ORDER_ID}/billing`]: billing };
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await expect(page.getByTestId('orderBilling')).toBeVisible();
  await expect(page.getByTestId('payBtn')).toHaveCount(0);
  await expect(page.getByTestId('payNoRight')).toBeVisible();
  await expect(page.getByTestId('orderBilling').getByText('Змінити платника')).toHaveCount(0);
  await expect(page.getByTestId('orderBilling').getByText('Рахунок платнику')).toHaveCount(0);
});

test('картка замовлення: касир бачить прийом оплати, рахунок і зміну платника', async ({ page }) => {
  const order = { id: ORDER_ID, orderNumber: '2611-275001', status: 'NEW', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [], patient: { id: 'p1', fullName: 'Платна Олена', lastName: 'Платна', firstName: 'Олена', gender: 'F' }, tests: [], samples: [] };
  const billing = { id: ORDER_ID, payerId: 'p1', payerName: 'Страхова', payerKind: 'INSURANCE', total: 100, payerAmount: 80, patientAmount: 20, paidAmount: 0, due: 20, refundDue: 0, charges: [], payments: [], invoices: [] };
  const api = { [`/api/v1/lab/orders/${ORDER_ID}`]: order, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [], [`/api/v1/lab/orders/${ORDER_ID}/billing`]: billing };
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2, PaymentAdd: 2, OrderPayerChange: 2, InvoiceIssue: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await expect(page.getByTestId('payBtn')).toBeVisible();
  await expect(page.getByTestId('payNoRight')).toHaveCount(0);
  await expect(page.getByTestId('orderBilling').getByText('Змінити платника')).toBeVisible();
  await expect(page.getByTestId('orderBilling').getByText('Рахунок платнику')).toBeVisible();
});
