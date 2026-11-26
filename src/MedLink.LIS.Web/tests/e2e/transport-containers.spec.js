const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } };
const DEPARTMENTS = { items: [{ id: 'dep-cp', name: 'Пункт забору №1', labKind: 'COLLECTION_POINT' }, { id: 'dep-lab', name: 'Лабораторія', labKind: 'LABORATORY' }], total: 2 };
const TYPE = { id: 'ct-1', code: 'TB-6', name: 'Термобокс на 6', capacity: 6, tempMinC: 2, tempMaxC: 8, isReusable: true, isActive: true };
const base = { typeId: 'ct-1', typeCode: 'TB-6', typeName: 'Термобокс на 6', capacity: 6, tempMinC: 2, tempMaxC: 8, isReusable: true, originDepartmentId: 'dep-cp', originDepartmentName: 'Пункт забору №1', destinationDepartmentId: 'dep-lab', destinationDepartmentName: 'Лабораторія', missingCount: 0, extraCount: 0, damagedCount: 0, hasDiscrepancies: false, discrepancies: { missing: [], damaged: [], extra: [] }, createdOn: '2026-11-23T08:00:00Z' };
const FREE = { ...base, id: 'c-1', barcode: 'TC00000001', status: 'FREE', itemsCount: 0, freeSlots: 6, items: [], allowedActions: [{ action: 'PACK' }, { action: 'DELETE' }] };
const PACKED = { ...FREE, status: 'PACKING', itemsCount: 1, freeSlots: 5, items: [{ id: 'it-1', barcode: '1000000031', position: 1, status: 'PACKED' }], allowedActions: [{ action: 'PACK' }, { action: 'UNPACK' }, { action: 'SEAL' }] };
const SEALED = { ...PACKED, status: 'SEALED', temperatureSeal: 4.5, manifestId: 'm-9', manifestNumber: 'MF-2611-0009', allowedActions: [{ action: 'DISPATCH' }] };
const TRANSIT = { ...base, id: 'c-2', barcode: 'TC00000002', status: 'IN_TRANSIT', temperatureSeal: 5, itemsCount: 3, freeSlots: 3, manifestNumber: 'MF-2611-0010',
  items: [{ id: 'a', barcode: '1000000041', position: 1, status: 'PACKED' }, { id: 'b', barcode: '1000000042', position: 2, status: 'PACKED' }, { id: 'c', barcode: '1000000043', position: 3, status: 'PACKED' }],
  allowedActions: [{ action: 'RECEIVE' }] };
const RECEIVED = { ...TRANSIT, status: 'RECEIVED', temperatureReceipt: 5, hasDiscrepancies: true, missingCount: 1, extraCount: 1, damagedCount: 1,
  discrepancies: { missing: ['1000000043'], damaged: ['1000000042'], extra: ['99999999'] },
  items: [{ id: 'a', barcode: '1000000041', position: 1, status: 'RECEIVED' }, { id: 'b', barcode: '1000000042', position: 2, status: 'DAMAGED' }, { id: 'c', barcode: '1000000043', position: 3, status: 'MISSING' }],
  allowedActions: [{ action: 'RETURN' }] };

function api () {
  return {
    '/api/v1/lab/dictionaries/departments': DEPARTMENTS,
    '/api/v1/lab/logistics/container-types': [TYPE],
    '/api/v1/lab/logistics/containers': [TRANSIT],
    '/api/v1/lab/logistics/containers/by-barcode/TC00000002': TRANSIT,
    '/api/v1/lab/logistics/manifests': [],
    '/api/v1/lab/logistics/couriers': [{ id: 'emp-c', fullName: 'Ткаченко', phone: '+380670000005' }]
  };
}

async function pick (page, testId, text) {
  await expect(page.locator('.q-menu')).toHaveCount(0);
  await page.getByTestId(testId).click();
  await page.locator('.q-menu .q-item').filter({ hasText: text }).first().click();
  await expect(page.locator('.q-menu')).toHaveCount(0);
}

test('вкладка «Контейнери»: новий контейнер, укладка в місце і запечатування з маршрутним листом', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  const bodies = {};
  for (const [path, reply] of [['/containers', FREE], ['/containers/c-1/pack', PACKED], ['/containers/c-1/seal', SEALED], ['/containers/c-1/dispatch', { ...SEALED, status: 'IN_TRANSIT', allowedActions: [] }]]) {
    await page.route(`**/api/v1/lab/logistics${path}`, route => {
      if (route.request().method() !== 'POST') return route.fallback();
      bodies[path] = route.request().postDataJSON();
      return route.fulfill({ status: path === '/containers' ? 201 : 200, json: reply });
    });
  }
  await page.goto('/laboratory/logistics');
  await page.getByTestId('tabContainers').click();
  await expect(page.getByTestId('containersTable')).toContainText('TC00000002');
  await expect(page.getByTestId('containersTable')).toContainText('У дорозі');
  await expect(page.getByTestId('createManifestBtn')).toHaveCount(0);

  await page.getByTestId('createContainerBtn').click();
  await expect(page.getByTestId('containerCreateConfirm')).toBeDisabled();
  await pick(page, 'containerTypeSelect', 'Термобокс на 6');
  await pick(page, 'containerOrigin', 'Пункт забору №1');
  await pick(page, 'containerDestination', 'Лабораторія');
  await page.getByTestId('containerCreateConfirm').click();
  await expect.poll(() => bodies['/containers']).toEqual({ typeId: 'ct-1', originDepartmentId: 'dep-cp', destinationDepartmentId: 'dep-lab' });

  const card = page.getByTestId('containerCard');
  await expect(page.getByTestId('containerCardBarcode')).toHaveText('TC00000001');
  await expect(card.getByTestId('containerSealBtn')).toHaveCount(0);
  await page.getByTestId('containerScanInput').fill('1000000031');
  await page.getByTestId('containerScanInput').press('Enter');
  await expect.poll(() => bodies['/containers/c-1/pack']).toEqual({ barcode: '1000000031' });
  await expect(page.getByTestId('containerSlot-1')).toContainText('1000000031');

  await card.getByTestId('containerSealBtn').click();
  await page.getByTestId('sealTemperature').fill('12');
  await expect(page.getByTestId('sealDialog')).toContainText('Поза режимом');
  await page.getByTestId('sealTemperature').fill('4,5');
  await expect(page.getByTestId('sealDialog')).not.toContainText('Поза режимом');
  await page.getByTestId('sealConfirm').click();
  await expect.poll(() => bodies['/containers/c-1/seal']).toEqual({ temperatureSeal: 4.5 });
  await expect(card).toContainText('MF-2611-0009');
  await expect(card.getByTestId('containerDispatchBtn')).toBeVisible();

  await card.getByTestId('containerDispatchBtn').click();
  await pick(page, 'containerCourierName', 'Ткаченко');
  await expect(page.getByTestId('containerCourierPhone')).toHaveValue('+380670000005');
  await page.getByTestId('dispatchConfirm').click();
  await expect.poll(() => bodies['/containers/c-1/dispatch']).toEqual({ courierName: 'Ткаченко', courierPhone: '+380670000005' });
});

test('прийом контейнера цілком: відсутня, пошкоджена й зайва пробірки', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  let body = null;
  await page.route('**/api/v1/lab/logistics/containers/c-2/receive', route => { body = route.request().postDataJSON(); return route.fulfill({ json: RECEIVED }); });
  await page.goto('/laboratory/logistics?tab=containers');
  await page.getByTestId('receiveContainerBtn').click();
  await page.getByTestId('receiveContainerScan').fill('TC00000002');
  await page.getByTestId('receiveContainerScan').press('Enter');
  const dialog = page.getByTestId('receiveContainerDialog');
  await expect(dialog).toContainText('Очікується (3)');
  for (const bc of ['1000000041', '1000000042', '99999999']) {
    await page.getByTestId('receiveSampleScan').fill(bc);
    await page.getByTestId('receiveSampleScan').press('Enter');
  }
  await expect(page.getByTestId('receiveSampleError')).toContainText('99999999');
  await page.getByTestId('receiveDamaged-1000000042').click();
  await expect(page.getByTestId('receiveSummary')).toContainText('Відскановано 2 з 3 · відсутні: 1 · пошкоджені: 1 · зайві: 1');
  await expect(page.getByTestId('receiveContainerConfirm')).toBeDisabled();
  await page.getByTestId('receiveTemperature').fill('5');
  await page.getByTestId('receiveContainerConfirm').click();
  await expect.poll(() => body).not.toBeNull();
  expect([body.temperatureReceipt, body.scannedBarcodes.sort(), body.damagedBarcodes]).toEqual([5, ['1000000041', '1000000042', '99999999'], ['1000000042']]);
  await expect(page.getByTestId('containerDiscrepancyBanner')).toContainText('відсутні — 1000000043');
  await expect(page.getByTestId('containerDiscrepancyBanner')).toContainText('пошкоджені — 1000000042');
  await expect(page.getByTestId('containerDiscrepancyBanner')).toContainText('зайві — 99999999');
  await expect(page.getByTestId('containerReturnBtn')).toBeVisible();
});

test('тип тари, що використовується, переходить в архів', async ({ page }) => {
  await signedIn(page, { ...FULL, api: api() });
  await page.route('**/api/v1/lab/logistics/container-types/ct-1', route => route.fulfill({ json: { id: 'ct-1', deleted: false, deactivated: true, dependencies: 2, message: 'Тип використовується в 2 контейнерах — переведено в архів' } }));
  await page.goto('/laboratory/logistics?tab=containers');
  await page.getByTestId('containerTypesBtn').click();
  const dialog = page.getByTestId('containerTypesDialog');
  await dialog.getByTestId('containerTypesTable').getByText('Термобокс на 6').click();
  await expect(dialog.getByTestId('typeCode')).toHaveValue('TB-6');
  await dialog.getByTestId('typeDelete').click();
  await page.locator('.q-dialog').getByRole('button', { name: 'Підтвердити' }).click();
  await expect(page.locator('.q-notification').filter({ hasText: 'переведено в архів' })).toBeVisible();
});
