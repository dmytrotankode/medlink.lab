const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ANALYZERS = [{ id: 'an-1', code: 'BIO-1', name: 'Біохімія BS-240', isOnline: true }];
const EXPIRED = {
  id: 'cal-1', analyzerId: 'an-1', analyzerName: 'Біохімія BS-240', testCode: 'CRP', calibratorLot: 'CAL-OLD', calibratorName: 'Калібратор CRP', performedAt: '2026-09-01T08:00:00Z',
  calibrationValue: 1.02, unit: 'мг/л', accepted: true, validUntil: '2026-10-01T08:00:00Z', nextDueAt: '2026-10-01T08:00:00Z', status: 'EXPIRED', statusText: 'Протерміноване', daysLeft: -53
};
const EXPIRING = { ...EXPIRED, id: 'cal-2', testCode: 'ALB', calibratorLot: 'CAL-NEW', validUntil: '2026-11-26T08:00:00Z', nextDueAt: '2026-11-26T08:00:00Z', status: 'EXPIRING', statusText: 'Спливає', daysLeft: 3 };

function journalApi () {
  return {
    '/api/v1/lab/analyzers': ANALYZERS,
    '/api/v1/lab/calibrations': [EXPIRED, EXPIRING],
    '/api/v1/lab/calibrations/summary': [EXPIRED, EXPIRING],
    '/api/v1/lab/reagents/lots': [{ id: 'lot-1', analyzerId: 'an-1', reagentName: 'CRP latex', lotNumber: 'L-77' }]
  };
}

test('журнал калібрувань показує протерміноване й спливаюче калібрування та вносить новий запис', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: journalApi() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/calibrations') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/calibration');
  const alerts = page.getByTestId('calibrationAlerts');
  await expect(alerts).toContainText('калібрування протерміноване');
  await expect(alerts).toContainText('калібрування спливає');
  await expect(alerts).toContainText('залишилось діб: 3');
  const table = page.getByTestId('calibrationTable');
  await expect(table).toContainText('CAL-OLD');
  await expect(table).toContainText('Протерміноване');
  await expect(table).toContainText('Спливає');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Калібрування приладів');

  await page.getByTestId('calibrationCreate').click();
  const dialog = page.getByTestId('calibrationDialog');
  await dialog.getByTestId('calSave').click();
  await expect(dialog).toContainText('Оберіть аналізатор і вкажіть лот калібратора');
  await dialog.getByTestId('calAnalyzer').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Біохімія BS-240' }).click();
  await dialog.getByTestId('calCalibratorLot').fill('CAL-FRESH');
  await dialog.getByTestId('calValidDays').fill('45');
  await dialog.getByTestId('calSave').click();
  await expect.poll(() => posts.length).toBe(1);
  expect([posts[0].analyzerId, posts[0].calibratorLot, posts[0].validDays, posts[0].accepted, posts[0].testCode]).toEqual(['an-1', 'CAL-FRESH', 45, true, null]);
});

test('без права видалення кнопка видалення запису недоступна, без права перегляду — «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { CalibrationsRead: 2, CalibrationCreate: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: journalApi() });
  await page.goto('/laboratory/calibration');
  await expect(page.getByTestId('calibrationTable')).toContainText('CAL-OLD');
  await expect(page.getByTestId('calibrationCreate')).toBeEnabled();
  await expect(page.getByRole('button', { name: 'Видалити запис' }).first()).toBeDisabled();

  await page.unrouteAll({ behavior: 'ignoreErrors' });
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: journalApi() });
  await page.goto('/laboratory/calibration');
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Калібрування приладів');
});

test('налаштування: блокування при простроченому калібруванні та строк нагадування зберігаються', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', blockOnExpiredCalibration: false, calibrationWarnDays: 7, reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await page.getByTestId('settingsBlockCalibration').click();
  await page.getByTestId('settingsCalibWarnDays').fill('10');
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect([puts[0].blockOnExpiredCalibration, puts[0].calibrationWarnDays]).toEqual([true, 10]);
});

test('прострочене калібрування: повідомлення веде до журналу калібрувань', async ({ page }) => {
  const row = { orderTestId: 'ot-crp-1', orderId: 'o-crp-1', orderNumber: '2611-000888', barcode: '1000000023', patientName: 'Калібрувальна О. П.', testCode: 'CRP', testName: 'С-реактивний білок', value: '2.0', numericValue: 2.0, unit: 'мг/л', flag: 'NORMAL', status: 'NEEDS_REVIEW', orderStatus: 'IN_PROGRESS', calibrationWarning: 'Калібрування протерміноване', allowedActions: [] };
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: { '/api/v1/lab/worklist': { items: [row], total: 1 }, ...journalApi() } });
  await page.route('**/api/v1/lab/results/ot-crp-1/rerun', route => route.fulfill({ status: 409, json: { title: 'Конфлікт стану', status: 409, detail: 'Введення результату неможливе: Калібрування приладу «Біохімія BS-240» для CRP протерміноване.', code: 'CALIBRATION_EXPIRED' } }));
  await page.goto('/laboratory/workstation');
  await page.getByRole('row').filter({ hasText: 'С-реактивний білок' }).locator('button').filter({ hasText: 'replay' }).click();
  await page.getByTestId('rerunDialog').getByTestId('rerunConfirm').click();
  const note = page.locator('.q-notification').filter({ hasText: 'протерміноване' });
  await expect(note).toBeVisible();
  await note.getByRole('button', { name: 'Журнал калібрувань' }).click();
  await expect(page).toHaveURL(/\/laboratory\/calibration/);
  await expect(page.getByTestId('calibrationPage')).toBeVisible();
});
