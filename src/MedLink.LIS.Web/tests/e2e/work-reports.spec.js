const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const SUMMARY = {
  analyzers: [{ id: 'a1', name: 'Біохімічний аналізатор', kind: 'ANALYZER', location: 'Лабораторія', isOnline: true, longOffline: false, lockouts: [], lockoutNames: [], queue: 3, inAnalysis: 1, results: 2, cito: 1 }],
  noEquipment: 4, patients: 2, services: 2, total: 10
};
const NONE = { analyzerId: 'none', analyzer: 'Без обладнання', total: 1, items: [{ position: 1, orderTestId: 't1', orderId: 'o1', orderNumber: '2611-244001', barcode: '90000001', patientName: 'Робоча Анна', service: 'Біохімія', testCode: 'K', sourceLabel: 'Поліклініка', view: 'none', viewLabel: 'Без обладнання', isCito: false }] };
const PATIENTS = [{ patientId: 'p1', patientName: 'Робоча Анна', orders: 1, total: 2, done: 1, cito: false, sources: ['POLYCLINIC'], department: 'Терапія' }];
const BY_PATIENT = {
  patientId: 'p1', patientName: 'Робоча Анна', ageGender: '40 р., Ж',
  orders: [{ orderId: 'o1', orderNumber: '2611-244001', orderDatetime: '2026-11-23T08:00:00Z', sourceLabel: 'Поліклініка', isCito: false, services: [{ service: 'Біохімія', done: 1, total: 2, tests: [{ orderTestId: 't1', testCode: 'GLU', value: '5,2', view: 'ver', viewLabel: 'Верифіковано', analyzer: 'Біохімічний аналізатор' }, { orderTestId: 't2', testCode: 'K', view: 'none', viewLabel: 'Без обладнання' }] }] }]
};
const LIST = [
  { type: 'cumulative', title: 'Кумулятивний звіт пацієнта', description: 'Динаміка результатів пацієнта в одній таблиці' },
  { type: 'workload', title: 'Навантаження: секції та послуги', description: 'Скільки направлень і показників по кожній секції та послузі' }
];
const WORKLOAD = {
  type: 'workload', title: 'Навантаження: секції та послуги · 01.11.2026–23.11.2026', note: 'Примітка звіту',
  columns: [{ key: 'section', label: 'Секція', numeric: false }, { key: 'orders', label: 'Направлень', numeric: true }],
  rows: [{ section: 'Біохімія', orders: 12 }], totalRow: { section: 'Разом', orders: 1234 }
};

test('робота за направленнями: аналізатори, без обладнання і пацієнти', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ReportsRead: 2, OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: {
    '/api/v1/lab/work/summary': SUMMARY, '/api/v1/lab/work/by-analyzer/none': NONE, '/api/v1/lab/work/by-patient': PATIENTS, '/api/v1/lab/work/by-patient/p1': BY_PATIENT
  } });
  await page.goto('/laboratory/work');
  await expect(page.getByTestId('workByReferralsPage')).toContainText('Біохімічний аналізатор');
  await expect(page.getByTestId('wkTileNoEquipment')).toContainText('4');
  await page.getByTestId('wkTileNoEquipment').click();
  await expect(page.getByTestId('workByReferralsPage')).toContainText('2611-244001');
  await page.getByTestId('wkTabPatients').click();
  await page.locator('.q-item').filter({ hasText: 'Робоча Анна' }).click();
  await expect(page.getByTestId('workByReferralsPage')).toContainText('Біохімія · 1/2');
  const exports = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === '/api/v1/lab/work/export') exports.push(Object.fromEntries(u.searchParams)); });
  await page.getByTestId('wkExport').click();
  await expect.poll(() => exports.length).toBe(1);
  expect([exports[0].view, exports[0].key, exports[0].status]).toEqual(['patient', 'p1', 'active']);
});

test('звіти лабораторії: табличний звіт з підсумком і XLSX', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ReportsRead: 2, OrdersRead: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    '/api/v1/lab/reports': LIST, '/api/v1/lab/reports/workload': WORKLOAD
  } });
  const calls = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === '/api/v1/lab/reports/workload') calls.push(Object.fromEntries(u.searchParams)); });
  await page.goto('/laboratory/reports');
  await page.getByTestId('report-workload').click();
  await expect(page.getByTestId('reportTotalRow')).toContainText('Разом');
  await expect(page.getByTestId('labReportsPage')).toContainText('Примітка звіту');
  await page.getByTestId('reportXlsx').click();
  await expect.poll(() => calls.length).toBe(2);
  expect(calls[1].format).toBe('xlsx');
});

test('звіти лабораторії: реєстратор без права бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} } });
  await page.goto('/laboratory/reports');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await page.goto('/laboratory/work');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});

test('дашборд: плитка «Показники без приладу» веде на роботу за направленнями', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/worklist/summary': { pending: 1, needsReview: 0, cito: 0, noEquipment: 3, distributionPending: 0 },
    '/api/v1/lab/work/summary': SUMMARY
  } });
  await page.goto('/laboratory/dashboard');
  const tile = page.locator('.kpi-tile').filter({ hasText: 'Показники без приладу' });
  await expect(tile).toContainText('3');
  await expect(tile).toContainText('показники не закріплено');
  await tile.click();
  await expect(page).toHaveURL(/\/laboratory\/work$/);
});
