const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const NONE = { mode: 'MOCK', simulated: true, level: 'L0', state: 'none', label: 'ЄСОЗ: не підключено', loginAvailable: true, testCertificate: { drfo: '3000000001', name: 'Тестовий співробітник', certSerial: 'DEMO-0001-KEP' } };
const ACTIVE = { ...NONE, level: 'L2', state: 'active', label: 'ЄСОЗ: сесія активна' };

test('сесія ЄСОЗ: після входу в шапці «сесія активна», код входу передається на підтвердження', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: { '/api/v1/lab/ehealth/session/link': { simulated: true, url: null, code: 'mock-abc123', scopes: 'job:read' } } });
  let signed = false;
  const callbacks = [];
  await page.route('**/api/v1/lab/ehealth/session', route => route.fulfill({ json: signed ? ACTIVE : NONE }));
  await page.route('**/api/v1/lab/ehealth/session/callback', route => { callbacks.push(route.request().postDataJSON()); signed = true; return route.fulfill({ json: ACTIVE }); });
  await page.goto('/laboratory/dashboard');
  const chip = page.getByTestId('ehealthChip');
  await expect(chip).toContainText('ЄСОЗ: не підключено');
  await chip.click();
  const dialog = page.getByTestId('ehealthLoginDialog');
  await expect(dialog).toContainText('Тестовий сертифікат КЕП');
  await page.getByTestId('ehealthSignIn').click();
  await expect(dialog).toContainText('Ви увійшли в ЄСОЗ');
  await expect(chip).toContainText('ЄСОЗ: сесія активна');
  expect(callbacks).toEqual([{ code: 'mock-abc123' }]);
  await expect(page.getByTestId('ehealthSignOut')).toBeVisible();
});

test('сторінка повернення з ЄСОЗ передає код і показує результат або відмову ЄСОЗ', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: { '/api/v1/lab/ehealth/session': NONE } });
  const callbacks = [];
  await page.route('**/api/v1/lab/ehealth/session/callback', route => { callbacks.push(route.request().postDataJSON()); return route.fulfill({ json: ACTIVE }); });
  await page.goto('/laboratory/ehealth-callback?code=XYZ-777');
  await expect(page.getByTestId('ehealthCallbackText')).toContainText('Вхід в ЄСОЗ виконано');
  expect(callbacks).toEqual([{ code: 'XYZ-777' }]);
  await page.goto('/laboratory/ehealth-callback?error=access_denied');
  await expect(page.getByTestId('ehealthCallbackText')).toContainText('ЄСОЗ відхилила вхід.');
  expect(callbacks.length).toBe(1);
});

test('профіль без права перегляду ЄСОЗ не бачить індикатор сесії і не відкриває сторінку входу', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: { '/api/v1/lab/ehealth/session': NONE } });
  await page.goto('/laboratory/orders');
  await expect(page.locator('body')).toContainText('Реєстрація направлень');
  await expect(page.getByTestId('ehealthChip')).toHaveCount(0);
  await page.goto('/laboratory/ehealth-callback?code=XYZ');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});
