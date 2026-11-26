const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };
const DEPARTMENTS = { items: [{ id: 'dep-cp', name: 'Пункт забору №1', labKind: 'COLLECTION_POINT' }, { id: 'dep-lab', name: 'Лабораторія', labKind: 'LABORATORY' }, { id: 'dep-ter', name: 'Терапія', labKind: 'CLINICAL' }], total: 3 };
const COLLECTED = { items: [{ id: 's-1', barcode: '1000000021', status: 'COLLECTED', patientName: 'Коваль О. П.', tubeTypeName: 'Пробірка EDTA' }], total: 1 };
const DISPATCHED = { id: 'm-1', manifestNumber: 'MF-2611-0001', originDepartmentId: 'dep-cp', destinationDepartmentId: 'dep-lab', courierName: 'Ткаченко', temperatureDispatch: 4, status: 'DISPATCHED', items: [{ id: 'i-1', barcode: '1000000021', status: 'EN_ROUTE' }], tempMinC: 2, tempMaxC: 8, temperatureRegime: '2…8 °C', allowedActions: [{ action: 'RECEIVE' }] };
const VIOLATED = { ...DISPATCHED, id: 'm-2', manifestNumber: 'MF-2611-0002', status: 'RECEIVED', temperatureReceipt: 12, isColdChainViolated: true, allowedActions: [] };
const LOCKED = { ...DISPATCHED, id: 'm-3', manifestNumber: 'MF-2611-0003', allowedActions: [] };

function api () {
  return {
    '/api/v1/lab/dictionaries/departments': DEPARTMENTS,
    '/api/v1/lab/samples': COLLECTED,
    '/api/v1/lab/logistics/manifests': [DISPATCHED, VIOLATED, LOCKED],
    '/api/v1/lab/logistics/couriers': [{ id: 'emp-c', fullName: 'Ткаченко', phone: '+380670000005' }]
  };
}

async function pick (page, testId, text) {
  await expect(page.locator('.q-menu')).toHaveCount(0);
  await page.getByTestId(testId).click();
  await page.locator('.q-menu .q-item').filter({ hasText: text }).first().click();
  await expect(page.locator('.q-menu')).toHaveCount(0);
}

test('маршрутний лист: однакові відправник і отримувач та порожня температура відправки не дають зберегти', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/logistics/manifests') posts.push(r.postDataJSON()); });
  await page.route('**/api/v1/lab/logistics/manifests', route => (route.request().method() === 'POST' ? route.fulfill({ status: 201, json: { ...DISPATCHED, id: 'm-new' } }) : route.fallback()));
  await page.goto('/laboratory/logistics');
  await page.getByTestId('createManifestBtn').click();
  const dialog = page.getByTestId('manifestDialog');
  await expect(page.getByTestId('manifestHint')).toContainText('звідки, куди, кур’єр, температура відправки, проби');
  await expect(page.getByTestId('manifestSave')).toBeDisabled();

  await page.getByTestId('lgDestination').click();
  await expect(page.locator('.q-menu .q-item')).toHaveCount(1);
  await page.locator('.q-menu .q-item').filter({ hasText: 'Лабораторія' }).click();
  await pick(page, 'lgOrigin', 'Лабораторія');
  await expect(page.getByTestId('lgOrigin')).toContainText('Лабораторія');
  await expect(dialog).toContainText('Відправник і отримувач мають бути різними');
  await expect(page.getByTestId('manifestHint')).toContainText('різні відправник і отримувач');

  await pick(page, 'lgOrigin', 'Пункт забору №1');
  await expect(dialog).not.toContainText('Відправник і отримувач мають бути різними');
  await pick(page, 'courierName', 'Ткаченко');
  await page.getByTestId('manifestBarcodes').first().click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Коваль О. П.' }).click();
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('manifestHint')).toHaveText('Не заповнено: температура відправки');
  await expect(page.getByTestId('manifestSave')).toBeDisabled();
  await page.getByTestId('tempDispatch').fill('4,5');
  await expect(page.getByTestId('manifestHint')).toHaveCount(0);
  await page.getByTestId('manifestSave').click();
  await expect.poll(() => posts.length).toBe(1);
  expect([posts[0].originDepartmentId, posts[0].destinationDepartmentId, posts[0].courierName, posts[0].courierPhone, posts[0].temperatureDispatch, posts[0].barcodes]).toEqual(['dep-cp', 'dep-lab', 'Ткаченко', '+380670000005', 4.5, ['1000000021']]);
});

test('кур’єр підставляється сам, а список проб кур’єр не запитує', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ManifestCreate: 2, ManifestEdit: 2, ManifestDispatch: 2, ManifestReceive: 2 } }, labRole: 'COURIER', clinic: { modules: {} }, api: api() });
  const sampleCalls = [];
  page.on('request', r => { if (new URL(r.url()).pathname === '/api/v1/lab/samples') sampleCalls.push(r.url()); });
  await page.goto('/laboratory/logistics');
  await expect(page.getByTestId('manifestsTable')).toContainText('MF-2611-0001');
  await page.getByTestId('createManifestBtn').click();
  await expect(page.getByTestId('courierName')).toContainText('Тестовий співробітник');
  await expect(page.getByTestId('manifestDialog')).toContainText('Забраних проб, що очікують відправки: 0');
  expect(sampleCalls).toEqual([]);
});

test('дії рядка — з дозволених сервером, прийом із порушенням вимагає примітку', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/logistics/manifests/m-1/receive') posts.push(r.postDataJSON()); });
  await page.route('**/api/v1/lab/logistics/manifests/m-1/receive', route => route.fulfill({ json: { ...DISPATCHED, status: 'RECEIVED', isColdChainViolated: true, temperatureReceipt: 12, allowedActions: [] } }));
  await page.goto('/laboratory/logistics');
  const table = page.getByTestId('manifestsTable');
  const rowOf = n => table.locator('tbody tr').filter({ hasText: n });
  await expect(rowOf('MF-2611-0002')).toContainText('Прийнято з порушенням');
  await expect(rowOf('MF-2611-0002').getByTestId('manifestReceiveBtn')).toHaveCount(0);
  await expect(rowOf('MF-2611-0003').getByTestId('manifestReceiveBtn')).toHaveCount(0);
  await expect(rowOf('MF-2611-0003').getByTestId('manifestEditBtn')).toHaveCount(0);
  await expect(rowOf('MF-2611-0001').getByTestId('manifestEditBtn')).toHaveCount(0);
  await expect(rowOf('MF-2611-0001').getByTestId('manifestDeleteBtn')).toHaveCount(0);

  await rowOf('MF-2611-0001').getByTestId('manifestReceiveBtn').click();
  await page.getByTestId('tempReceipt').fill('12');
  await expect(page.getByTestId('tempWarning')).toContainText('Вкажіть причину або вжиті дії в примітках');
  await expect(page.getByTestId('receiveManifestConfirm')).toBeDisabled();
  await page.getByTestId('receiveNotes').fill('Термобокс відкрито в дорозі');
  await expect(page.getByTestId('receiveManifestConfirm')).toBeEnabled();
  await page.getByTestId('receiveManifestConfirm').click();
  await expect.poll(() => posts.length).toBe(1);
  expect([posts[0].temperatureReceipt, posts[0].notes, posts[0].receivedBarcodes]).toEqual([12, 'Термобокс відкрито в дорозі', ['1000000021']]);
  await expect(page.locator('.q-notification').filter({ hasText: 'Прийнято з порушенням холодового ланцюга' })).toBeVisible();
});
