const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };
const RACK = { id: 'rack-1', code: 'R-01', name: 'Кріобокс R-01', roomNumber: '101', freezerName: 'Морозильник 1', shelfNumber: '2', temperatureCelsius: -80, rowsCount: 6, colsCount: 10, isActive: true, capacity: 60, occupied: 0 };

function api () {
  return { '/api/v1/lab/biobank/racks': [RACK], '/api/v1/lab/biobank/racks/rack-1/cells': { cells: [] } };
}

function captureBodies (page, method, pattern) {
  const bodies = [];
  page.on('request', r => { if (r.method() === method && pattern.test(new URL(r.url()).pathname)) bodies.push(r.postDataJSON()); });
  return bodies;
}

test('біобанк: новий штатив надсилає поля API (морозильник, полиця, температура, рядки, стовпці)', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'POST', /\/api\/v1\/lab\/biobank\/racks$/);
  await page.route('**/api/v1/lab/biobank/racks', route => route.request().method() === 'POST'
    ? route.fulfill({ json: { ...RACK, id: 'rack-2', code: 'R-02' } })
    : route.fallback());
  await page.goto('/laboratory/biobank');
  await expect(page.getByTestId('rack-R-01')).toContainText('Морозильник 1 / 2');
  await expect(page.getByTestId('rack-R-01')).toContainText('−80 °C');
  await expect(page.getByTestId('rack-R-01')).toContainText('0/60');
  await expect(page.locator('[data-testid^="cell-"]')).toHaveCount(60);

  await page.getByTestId('rackCreate').click();
  const dlg = page.getByTestId('rackDialog');
  await page.getByTestId('rackCode').fill('R-02');
  await page.getByTestId('rackName').fill('Кріобокс R-02');
  await dlg.getByLabel('Морозильник').fill('Морозильник 3');
  await dlg.getByLabel('Полиця').fill('4');
  await dlg.getByLabel('Температура, °C').fill('-20,5');
  await dlg.getByLabel('Рядків').fill('5');
  await dlg.getByLabel('Стовпців').fill('9');
  await page.getByTestId('rackSave').click();

  await expect.poll(() => bodies.length).toBe(1);
  expect(bodies[0]).toEqual({ code: 'R-02', name: 'Кріобокс R-02', roomNumber: null, freezerName: 'Морозильник 3', shelfNumber: '4', temperatureCelsius: -20.5, rowsCount: 5, colsCount: 9 });
  for (const old of ['location', 'temperatureRegime', 'rows', 'cols']) expect(bodies[0]).not.toHaveProperty(old);
});

test('біобанк: зміна штатива заповнює форму з полів API і надсилає їх у PUT', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'PUT', /\/api\/v1\/lab\/biobank\/racks\/rack-1$/);
  await page.route('**/api/v1/lab/biobank/racks/rack-1', route => route.request().method() === 'PUT'
    ? route.fulfill({ json: RACK })
    : route.fallback());
  await page.goto('/laboratory/biobank');
  await page.getByTestId('rack-R-01').locator('button').first().click();
  const dlg = page.getByTestId('rackDialog');
  await expect(dlg.getByLabel('Морозильник')).toHaveValue('Морозильник 1');
  await expect(dlg.getByLabel('Полиця')).toHaveValue('2');
  await expect(dlg.getByLabel('Температура, °C')).toHaveValue('-80');
  await expect(dlg.getByLabel('Рядків')).toHaveValue('6');
  await expect(dlg.getByLabel('Стовпців')).toHaveValue('10');
  await page.getByTestId('rackSave').click();

  await expect.poll(() => bodies.length).toBe(1);
  expect(bodies[0]).toEqual({ code: 'R-01', name: 'Кріобокс R-01', roomNumber: '101', freezerName: 'Морозильник 1', shelfNumber: '2', temperatureCelsius: -80, rowsCount: 6, colsCount: 10 });
});

test('біобанк: без коду або температури штатив не надсилається', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = captureBodies(page, 'POST', /\/api\/v1\/lab\/biobank\/racks$/);
  await page.goto('/laboratory/biobank');
  await page.getByTestId('rackCreate').click();
  const dlg = page.getByTestId('rackDialog');
  await page.getByTestId('rackSave').click();
  await expect(dlg).toContainText('Вкажіть код штатива');
  await page.getByTestId('rackCode').fill('R-03');
  await dlg.getByLabel('Температура, °C').fill('');
  await page.getByTestId('rackSave').click();
  await expect(dlg).toContainText('Вкажіть температуру зберігання');
  expect(bodies).toHaveLength(0);
});
