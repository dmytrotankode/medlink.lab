const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const LOT = { id: 'lot-1', reagentName: 'Реагент CRP', name: 'Реагент CRP', lotNumber: 'CRP-77', testCode: 'CRP', testsInitial: 20, testsRemaining: 16, remainingTests: 16, minimumTests: 15, expiryDate: '2027-06-01T00:00:00Z', isActive: true };
const REPORT = {
  from: '2026-10-24', to: '2026-11-24', totals: { units: 4, shortfall: 2, records: 3, lots: 1 },
  byLot: [{ lotId: 'lot-1', reagentName: 'Реагент CRP', lotNumber: 'CRP-77', analyzer: 'Біохімія BS-240', testCode: 'CRP', units: 4, shortfall: 2, runs: 3, auto: 2, manual: 1, remaining: 16, minimum: 15, belowMinimum: false }],
  items: []
};

function api () {
  return { '/api/v1/lab/reagents/lots': [LOT], '/api/v1/lab/reagents/alerts': [], '/api/v1/lab/reagents/consumption': REPORT };
}

test('звіт витрат реагентів показує списано, нестачу й вимірювання по лоту', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api() });
  const asked = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === '/api/v1/lab/reagents/consumption') asked.push(u.searchParams); });
  await page.goto('/laboratory/reagents');
  await page.getByTestId('consumptionOpen').click();
  const dialog = page.getByTestId('consumptionDialog');
  await expect(dialog).toContainText('Списано: 4');
  await expect(dialog).toContainText('нестача: 2');
  await expect(dialog).toContainText('CRP-77');
  await expect(dialog).toContainText('Біохімія BS-240');
  await expect(dialog).toContainText('мін. 15');
  await expect.poll(() => asked.length).toBeGreaterThan(0);
  expect(asked[0].get('from')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
  expect(asked[0].get('to')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
});

test('ручне списання показує попередження про мінімальний залишок; без права звіт недоступний', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ReagentConsume: 2, ReagentLotCreate: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: api() });
  await page.route('**/api/v1/lab/reagents/lots/lot-1/consume', route => route.fulfill({ json: { ...LOT, testsRemaining: 14, warning: 'Залишок реагенту «Реагент CRP» (лот CRP-77) — 14, мінімум 15', shortfall: 0 } }));
  await page.goto('/laboratory/reagents');
  await expect(page.getByTestId('consumptionOpen')).toBeDisabled();
  await page.getByTestId('consume-CRP-77').click();
  await page.getByTestId('consumeTests').fill('2');
  await page.getByTestId('consumeConfirm').click();
  await expect(page.locator('.q-notification').filter({ hasText: 'мінімум 15' })).toBeVisible();
});
