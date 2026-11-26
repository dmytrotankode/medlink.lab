const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN' };
const DEPARTMENTS = { items: [{ id: 'dep-cp', name: 'Пункт забору №1' }, { id: 'dep-lab', name: 'Лабораторія' }], total: 2 };
const ROUTE = { id: 'route-1', code: 'R-NORTH', name: 'Північний', courierName: 'Ткаченко', courierPhone: null, maxTransitMinutes: 120, isActive: true, points: [{ id: 'p1', seq: 1, departmentId: 'dep-cp', departmentName: 'Пункт забору №1', plannedOffsetMinutes: 0 }, { id: 'p2', seq: 2, departmentId: 'dep-lab', departmentName: 'Лабораторія', plannedOffsetMinutes: 90 }] };
const MANIFEST = { id: 'man-1', manifestNumber: 'MF-2611-0001', courierName: 'Ткаченко', status: 'DISPATCHED', routeId: 'route-1', items: [] };
const TRACK = { manifestId: 'man-1', manifestNumber: 'MF-2611-0001', status: 'DISPATCHED', routeId: 'route-1', routeCode: 'R-NORTH', transitMinutes: 35, maxTransitMinutes: 120, inProgress: true, checkpoints: [], violations: [{ code: 'LATE_CHECKPOINT', label: 'Запізнення на контрольну точку', detail: 'Точка «Пункт забору №1»: прибуття через 40 хв при плані 0 хв (допуск 15 хв)' }] };

function routesApi () {
  return {
    '/api/v1/lab/dictionaries/departments': DEPARTMENTS,
    '/api/v1/lab/logistics/routes': [ROUTE],
    '/api/v1/lab/logistics/couriers': [{ id: 'emp-c', fullName: 'Ткаченко', phone: '+380670000005' }],
    '/api/v1/lab/logistics/manifests': [MANIFEST],
    '/api/v1/lab/logistics/manifests/man-1': MANIFEST,
    '/api/v1/lab/logistics/manifests/man-1/track': TRACK,
    '/api/v1/lab/logistics/route-report': { manifests: 4, withViolations: 2, avgTransitMinutes: 61.5, maxTransitMinutes: 140, byCode: [{ code: 'TRANSIT_TOO_LONG', label: 'Перевищено час у дорозі', count: 1 }], items: [{ ...TRACK, dispatchedAt: '2026-11-23T08:00:00Z', courierName: 'Ткаченко' }] },
    '/api/v1/lab/logistics/rejection-stats': { samples: 20, rejected: 2, rate: 10, byReason: [{ code: 'HEMOLYSIS', name: 'Гемоліз', count: 2, percent: 100 }], byDepartment: [{ departmentId: 'dep-cp', name: 'Пункт забору №1', samples: 20, rejected: 2, rate: 10 }], byNurse: [{ employeeId: 'e-n', name: 'Медсестра Коваль', collected: 10, rejected: 2, rate: 20 }] }
  };
}

test('маршрути кур\'єра: список, новий маршрут, звіт порушень і статистика відбраковки', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { preanalytics: true } }, api: routesApi() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/logistics/routes') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/courier-routes');
  await expect(page.getByTestId('labMenuDrawer')).toContainText("Маршрути кур'єра");
  const table = page.getByTestId('routesTable');
  await expect(table).toContainText('R-NORTH');
  await expect(table).toContainText('Пункт забору №1 → Лабораторія');
  await expect(table).toContainText('120 хв');

  await page.getByTestId('routeAdd').click();
  const dialog = page.getByTestId('routeDialog');
  await dialog.getByTestId('routeCode').fill('r-south');
  await dialog.getByTestId('routeName').fill('Південний');
  await dialog.getByTestId('routeCourierName').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Ткаченко' }).first().click();
  await expect(page.locator('.q-menu')).toHaveCount(0);
  await dialog.getByTestId('routePointAdd').click();
  await dialog.locator('.q-select').last().click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Лабораторія' }).click();
  await dialog.getByTestId('routeSave').click();
  await expect.poll(() => posts.length).toBe(1);
  expect([posts[0].code, posts[0].name, posts[0].courierName, posts[0].courierPhone, posts[0].points.length, posts[0].points[0].departmentId]).toEqual(['r-south', 'Південний', 'Ткаченко', '+380670000005', 1, 'dep-lab']);

  await page.getByTestId('tab-report').click();
  await expect(page.getByTestId('reportSummary')).toContainText('з порушеннями: 2');
  await expect(page.getByTestId('reportSummary')).toContainText('Перевищено час у дорозі: 1');
  await expect(page.getByTestId('reportTable')).toContainText('Запізнення на контрольну точку.');

  await page.getByTestId('tab-rejections').click();
  await expect(page.getByTestId('rejSummary')).toContainText('відбраковано: 2 (10%)');
  await expect(page.getByText('Медсестра Коваль')).toBeVisible();
});

test('кур\'єр бачить лише контрольні точки і фіксує точку маршрутного листа', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { CourierCheckpointScan: 2, ManifestRouteAssign: 2, OrdersRead: 2 } }, labRole: 'COURIER', clinic: { modules: { preanalytics: true } }, api: routesApi() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/logistics/manifests/man-1/checkpoints') posts.push(r.postDataJSON()); });
  await page.route('**/api/v1/lab/logistics/manifests/man-1/checkpoints', route => route.fulfill({ status: 201, json: { ...TRACK, checkpoints: [{ id: 'cp-1', departmentId: 'dep-cp', departmentName: 'Пункт забору №1', kind: 'STOP', scannedAt: '2026-11-23T08:40:00Z', temperature: 4.5, note: null }] } }));
  await page.goto('/laboratory/courier-routes');
  await expect(page.getByTestId('tab-track')).toBeVisible();
  await expect(page.getByTestId('tab-routes')).toHaveCount(0);
  await expect(page.getByTestId('tab-report')).toHaveCount(0);
  await page.getByTestId('trackManifest').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'MF-2611-0001' }).click();
  await page.getByTestId('cpDepartment').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Пункт забору №1' }).click();
  await page.getByLabel('t°, °C').fill('4,5');
  await page.getByTestId('cpScan').click();
  await expect.poll(() => posts.length).toBe(1);
  expect([posts[0].departmentId, posts[0].kind, posts[0].temperature]).toEqual(['dep-cp', 'STOP', 4.5]);
  await expect(page.getByTestId('checkpointsTable')).toContainText('Пункт забору №1');
  await expect(page.getByText('Запізнення на контрольну точку')).toBeVisible();
});

test('вимкнена розширена преаналітика показує «Модуль вимкнено» і ховає пункт меню', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { preanalytics: false } } });
  await page.goto('/laboratory/courier-routes');
  await expect(page.getByTestId('accessDenied')).toContainText('Модуль вимкнено');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText("Маршрути кур'єра");
});

test('без права перегляду і сканування маршрутів — «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: { preanalytics: true } } });
  await page.goto('/laboratory/courier-routes');
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText("Маршрути кур'єра");
});

function phlebotomyApi (settings) {
  const sample = { id: 's-1', orderId: 'o-1', barcode: '1000000011', status: 'PENDING', tubeTypeId: 1, tubeTypeName: 'Пробірка EDTA', biomaterialTypeId: 1, groupNumb: 1, externalBarcode: null };
  return {
    '/api/v1/lab/settings/lab': settings,
    '/api/v1/lab/orders/by-barcode/1000000011': { id: 'o-1', orderNumber: '2611-000011', patient: { lastName: 'Рулонна', firstName: 'Олена' }, samples: [sample], tests: [] },
    '/api/v1/lab/samples/1000000011/label': { barcode: '1000000011', zpl: '^XA^XZ' }
  };
}

test('забір у режимі попередньо надрукованих штрихкодів вимагає рулонний код і надсилає його разом із забором', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { preanalytics: true } }, api: phlebotomyApi({ name: 'Лабораторія', preprintedBarcodes: true, reportTemplates: {} }) });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/samples/1000000011/collect') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/phlebotomy?barcode=1000000011');
  await page.getByTestId('collectBtn').click();
  for (const id of ['chk-id', 'chk-fasting', 'chk-order', 'chk-mixing']) await page.getByTestId(id).click();
  const roll = page.getByTestId('collectRollBarcode');
  await expect(roll).toHaveAttribute('aria-label', 'Рулонний штрихкод пробірки (обов’язково)');
  await expect(page.getByTestId('collectConfirm')).toBeDisabled();
  await expect(page.getByText('Відскануйте рулонний штрихкод')).toBeVisible();
  await roll.fill(' ROLL-0001 ');
  await page.getByTestId('collectConfirm').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].externalBarcode).toBe('ROLL-0001');
});

test('без модуля преаналітики поле рулонного коду не показується і код не надсилається', async ({ page }) => {
  await signedIn(page, { ...FULL, clinic: { modules: { preanalytics: false } }, api: phlebotomyApi({ name: 'Лабораторія', preprintedBarcodes: true, reportTemplates: {} }) });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/samples/1000000011/collect') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/phlebotomy?barcode=1000000011');
  await page.getByTestId('collectBtn').click();
  for (const id of ['chk-id', 'chk-fasting', 'chk-order', 'chk-mixing']) await page.getByTestId(id).click();
  await expect(page.getByTestId('collectRollBarcode')).toHaveCount(0);
  await page.getByTestId('collectConfirm').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].externalBarcode).toBeUndefined();
});
