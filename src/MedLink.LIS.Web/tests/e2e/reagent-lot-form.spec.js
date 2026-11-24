const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };
const LOT = { id: 'lot-1', analyzerId: null, testCode: 'CRP', reagentName: 'Реагент CRP', reagentItemId: null, lotNumber: 'CRP-77', manufacturer: 'Mindray', testsInitial: 200, testsRemaining: 150, minimumTests: 40, expiryDate: '2027-06-01T00:00:00Z', openedAt: null, onboardStabilityDays: 28, isActive: true, unitsPerTest: 2 };
const ALERT = { id: 'lot-1', reagentName: 'Реагент CRP', lotNumber: 'CRP-77', analyzer: 'Біохімія BS-240', type: 'LOW_STOCK', severity: 'WARNING', message: 'Залишок 150 тестів (мінімум 40)' };

function api () {
  return { '/api/v1/lab/reagents/lots': [LOT], '/api/v1/lab/reagents/alerts': [ALERT] };
}

function captureBodies (page, method, pattern) {
  const bodies = [];
  page.on('request', r => { if (r.method() === method && pattern.test(new URL(r.url()).pathname)) bodies.push(r.postDataJSON()); });
  return bodies;
}

test('реагенти: список і попередження читають поля API (reagentName, testsRemaining / testsInitial)', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  await page.goto('/laboratory/reagents');
  const row = page.locator('[data-testid="lotsTable"] tbody tr').first();
  await expect(row).toContainText('Реагент CRP');
  await expect(row).toContainText('CRP-77');
  await expect(row).toContainText('/ 200');
  await expect(page.locator('.q-banner').filter({ hasText: 'Реагент CRP' })).toContainText('Залишок 150 тестів (мінімум 40)');
});

test('реагенти: новий лот надсилає поля API (reagentName, testsInitial, testsRemaining)', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'POST', /\/api\/v1\/lab\/reagents\/lots$/);
  await page.route('**/api/v1/lab/reagents/lots', route => route.request().method() === 'POST'
    ? route.fulfill({ json: { ...LOT, id: 'lot-2', lotNumber: 'GLU-12' } })
    : route.fallback());
  await page.goto('/laboratory/reagents');
  await page.getByTestId('lotCreate').click();
  const dlg = page.getByTestId('lotDialog');
  await page.getByTestId('lotName').fill('Реагент GLU');
  await page.getByTestId('lotNumber').fill('GLU-12');
  await dlg.getByLabel('Виробник').fill('Roche');
  await dlg.getByLabel('Тестів у партії *').fill('300');
  await expect(dlg.getByLabel('Залишок тестів')).toHaveValue('300');
  await page.getByTestId('lotExpiry').fill('2027-12-31');
  await page.getByTestId('lotSave').click();

  await expect.poll(() => bodies.length).toBe(1);
  expect(bodies[0]).toEqual({ reagentItemId: null, reagentName: 'Реагент GLU', lotNumber: 'GLU-12', manufacturer: 'Roche', analyzerId: null, testCode: null, testsInitial: 300, testsRemaining: 300, minimumTests: 50, expiryDate: '2027-12-31', openedAt: null, onboardStabilityDays: null, unitsPerTest: 1, isActive: true });
  for (const old of ['name', 'initialTests', 'remainingTests', 'testCodes', 'catalogNumber', 'storageConditions']) expect(bodies[0]).not.toHaveProperty(old);
});

test('реагенти: зміна лота заповнює форму з полів API і надсилає їх у PUT', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'PUT', /\/api\/v1\/lab\/reagents\/lots\/lot-1$/);
  await page.route('**/api/v1/lab/reagents/lots/lot-1', route => route.request().method() === 'PUT'
    ? route.fulfill({ json: LOT })
    : route.fallback());
  await page.goto('/laboratory/reagents');
  await page.locator('[data-testid="lotsTable"] tbody tr').first().getByRole('button', { name: 'Змінити лот' }).click();
  const dlg = page.getByTestId('lotDialog');
  await expect(page.getByTestId('lotName')).toHaveValue('Реагент CRP');
  await expect(dlg.getByLabel('Тестів у партії *')).toHaveValue('200');
  await expect(dlg.getByLabel('Залишок тестів')).toHaveValue('150');
  await dlg.getByLabel('Залишок тестів').fill('120');
  await page.getByTestId('lotSave').click();

  await expect.poll(() => bodies.length).toBe(1);
  expect(bodies[0]).toEqual({ reagentItemId: null, reagentName: 'Реагент CRP', lotNumber: 'CRP-77', manufacturer: 'Mindray', analyzerId: null, testCode: 'CRP', testsInitial: 200, testsRemaining: 120, minimumTests: 40, expiryDate: '2027-06-01', openedAt: null, onboardStabilityDays: 28, unitsPerTest: 2, isActive: true });
});

test('реагенти: без назви, тестів у партії або терміну лот не надсилається', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'POST', /\/api\/v1\/lab\/reagents\/lots$/);
  await page.goto('/laboratory/reagents');
  await page.getByTestId('lotCreate').click();
  const dlg = page.getByTestId('lotDialog');
  await page.getByTestId('lotSave').click();
  await expect(dlg).toContainText('Вкажіть назву реагенту та номер лота');
  await page.getByTestId('lotName').fill('Реагент GLU');
  await page.getByTestId('lotNumber').fill('GLU-12');
  await dlg.getByLabel('Тестів у партії *').fill('0');
  await page.getByTestId('lotSave').click();
  await expect(dlg).toContainText('Кількість тестів у партії має бути більшою за нуль');
  await dlg.getByLabel('Тестів у партії *').fill('10');
  await page.getByTestId('lotSave').click();
  await expect(dlg).toContainText('Вкажіть, до якої дати придатний лот');
  expect(bodies).toHaveLength(0);
});
