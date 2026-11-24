const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };
const ORDER_ROW = { id: 'a-1', at: '2026-11-24T08:00:00Z', userId: null, action: 'CREATE', entity: 'lab_order', entityId: 'b1000000-0000-4000-8000-000000000001', before: null, after: { orderNumber: '2611-000001' }, ip: '127.0.0.1' };
const TEST_ROW = { id: 'a-2', at: '2026-11-24T08:05:00Z', userId: null, action: 'ROUTE_TEST', entity: 'lab_order_test', entityId: 'b2000000-0000-4000-8000-000000000002', before: null, after: { testCode: 'GLU' }, ip: '127.0.0.1' };
const SAMPLE_ROW = { id: 'a-3', at: '2026-11-24T08:10:00Z', userId: null, action: 'COLLECT', entity: 'lab_order_sample', entityId: 'b3000000-0000-4000-8000-000000000003', before: null, after: { barcode: '1000000021' }, ip: '127.0.0.1' };

async function pickEntity (page, label) {
  await expect(page.locator('.q-menu')).toHaveCount(0);
  await page.getByTestId('auditEntity').click();
  await page.locator('.q-menu .q-item').filter({ hasText: label }).first().click();
  await expect(page.locator('.q-menu')).toHaveCount(0);
}

test('аудит: фільтр за об’єктом надсилає назви, які зберігає журнал, і показує ці записи; «Відкрити замовлення» — для запису направлення', async ({ page }) => {
  await signedIn(page, FULL);
  const entities = [];
  await page.route('**/api/v1/lab/audit**', route => {
    const entity = new URL(route.request().url()).searchParams.get('entity');
    entities.push(entity);
    const rows = [ORDER_ROW, TEST_ROW, SAMPLE_ROW].filter(r => !entity || r.entity === entity);
    return route.fulfill({ json: { items: rows, total: rows.length } });
  });
  await page.goto('/laboratory/audit');
  const rows = page.locator('[data-testid="auditTable"] tbody tr');
  await expect(rows).toHaveCount(3);

  await rows.filter({ hasText: 'Показник направлення' }).click();
  await expect(page.getByTestId('auditDiff')).toContainText('Показник направлення');
  await expect(page.getByTestId('auditOpenOrder')).toHaveCount(0);

  await pickEntity(page, /^Направлення$/);
  await expect.poll(() => entities[entities.length - 1]).toBe('lab_order');
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText('Направлення');
  await rows.first().click();
  await expect(page.getByTestId('auditOpenOrder')).toBeVisible();
  await expect(page.getByTestId('auditOpenOrder')).toHaveAttribute('href', `/laboratory/orders/${ORDER_ROW.entityId}`);

  await pickEntity(page, /^Пробірка$/);
  await expect.poll(() => entities[entities.length - 1]).toBe('lab_order_sample');
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText('Пробірка');
});
