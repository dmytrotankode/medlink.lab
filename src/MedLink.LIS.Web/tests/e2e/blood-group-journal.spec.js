const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a243000-0000-4000-8000-000000000001';
const JOURNAL = {
  title: 'Контрольний журнал реєстрації групи крові і резус приналежності · 01.11.2026–23.11.2026', labName: 'Лабораторія', total: 2,
  rows: [
    { no: 1, date: '2026-11-20T09:00:00Z', patientId: 'p1', patientName: 'Кровна Олена Петрівна', orderId: ORDER_ID, orderNumber: '2611-243001', bloodGroup: 'A(II)', rh: 'Rh+', performer: 'Лаборант Тест', device: 'Ручне введення' },
    { no: 2, date: '2026-11-21T09:00:00Z', patientId: 'p2', patientName: 'Резусна Іра', orderId: '0a243000-0000-4000-8000-000000000002', orderNumber: '2611-243002', bloodGroup: '', rh: 'Rh-', performer: '', device: '' }
  ]
};
const ORDER = {
  id: ORDER_ID, orderNumber: '2611-243001', status: 'RELEASED', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [],
  patient: { id: 'p1', fullName: 'Кровна Олена', lastName: 'Кровна', firstName: 'Олена', gender: 'F' }, tests: [], samples: []
};

test('журнал групи крові: формування за період і вивантаження', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { BloodGroupJournalRead: 2, OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: { blood_group_journal: true } }, api: {
    '/api/v1/lab/reports/blood-group-journal': JOURNAL
  } });
  const calls = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === '/api/v1/lab/reports/blood-group-journal') calls.push(Object.fromEntries(u.searchParams)); });
  await page.goto('/laboratory/reports/blood-group-journal');
  await expect(page.getByTestId('bgjTable')).toContainText('2611-243001');
  await expect(page.getByTestId('bgjTable')).toContainText('A(II)');
  await expect(page.getByTestId('bgjTable')).toContainText('Rh-');
  await page.getByTestId('bgjFrom').fill('2026-11-01');
  await page.getByTestId('bgjTo').fill('2026-11-23');
  await page.getByTestId('bgjRun').click();
  await expect.poll(() => calls.length).toBe(2);
  expect(calls[1]).toEqual({ from: '2026-11-01', to: '2026-11-23' });
  await page.getByTestId('bgjCsv').click();
  await expect.poll(() => calls.length).toBe(3);
  expect(calls[2]).toEqual({ from: '2026-11-01', to: '2026-11-23', format: 'csv' });
});

test('журнал групи крові: модуль вимкнено', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { blood_group_journal: false } } });
  await page.goto('/laboratory/reports/blood-group-journal');
  await expect(page.getByTestId('bloodGroupJournalPage')).toHaveCount(0);
});

test('журнал групи крові: кур\'єр бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LOGISTICS_COURIER', clinic: { modules: { blood_group_journal: true } } });
  await page.goto('/laboratory/reports/blood-group-journal');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});

test('картка замовлення: «Відкрити в МІС» за шаблоном посилання', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {}, misOpenEnabled: true }, api: {
    [`/api/v1/lab/orders/${ORDER_ID}`]: ORDER, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    [`/api/v1/lab/orders/${ORDER_ID}/mis-link`]: { enabled: true, available: false, url: null, reason: 'У замовлення немає ідентифікатора візиту/госпіталізації в МІС', missing: ['visitId'] }
  } });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await expect(page.getByTestId('orderOpenMis')).toBeVisible();
  await expect(page.getByTestId('orderOpenMis')).toBeDisabled();
});

test('налаштування: коди журналу групи крові і шаблон посилання МІС зберігаються', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', moduleBloodGroupJournal: true, bloodGroupTestCodes: 'BLOOD_ABO', rhTestCodes: 'RH_FACTOR', bloodGroupJournalOnlyVerified: false, misOpenUrlTemplate: null, reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await page.getByTestId('settingsBloodGroupCodes').fill('ABO_1,ABO_2');
  await page.getByTestId('settingsRhCodes').fill('RH_1');
  await page.getByTestId('settingsBloodGroupOnlyVerified').click();
  await page.getByTestId('settingsMisOpenUrl').fill('https://mis.example/p/{patientId}');
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect([puts[0].bloodGroupTestCodes, puts[0].rhTestCodes, puts[0].bloodGroupJournalOnlyVerified, puts[0].misOpenUrlTemplate]).toEqual(['ABO_1,ABO_2', 'RH_1', true, 'https://mis.example/p/{patientId}']);
});
