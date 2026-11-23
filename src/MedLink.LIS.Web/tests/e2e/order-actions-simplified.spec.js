const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a5d0000-0000-4000-8000-000000000001';
const ACTIONS = ['ENTER_RESULT', 'VERIFY', 'REJECT', 'CANCEL'];
const ORDER = {
  id: ORDER_ID, orderNumber: '2611-000001', status: 'IN_PROGRESS', orderDatetime: '2026-11-02T10:00:00Z', allowedActions: ACTIONS,
  patient: { id: 'p1', fullName: 'Спрощена Олена', lastName: 'Спрощена', firstName: 'Олена', gender: 'F' }, tests: [], samples: []
};

function api () {
  return { [`/api/v1/lab/orders/${ORDER_ID}`]: ORDER, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: ACTIONS };
}

test('спрощений процес: у картці замовлення одна дія «Виконано» і меню «Ще»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {}, simplifiedProcess: true }, api: api() });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  const bar = page.getByTestId('orderActions');
  await expect(bar.getByTestId('action-DONE')).toBeVisible();
  await expect(bar.getByTestId('action-DONE')).toContainText('Виконано');
  await expect(bar.getByTestId('action-ENTER_RESULT')).toBeVisible();
  await expect(bar.getByTestId('action-REJECT')).toHaveCount(0);
  await bar.getByTestId('orderActionsMore').click();
  await expect(page.locator('.q-menu').getByTestId('action-VERIFY')).toBeVisible();
  await expect(page.locator('.q-menu').getByTestId('action-REJECT')).toBeVisible();
  await expect(page.locator('.q-menu').getByTestId('action-CANCEL')).toBeVisible();
});

test('без спрощеного процесу панель дій картки не змінюється', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {}, simplifiedProcess: false }, api: api() });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  const bar = page.getByTestId('orderActions');
  for (const code of ACTIONS) await expect(bar.getByTestId(`action-${code}`)).toBeVisible();
  await expect(bar.getByTestId('action-DONE')).toHaveCount(0);
  await expect(bar.getByTestId('orderActionsMore')).toHaveCount(0);
});
