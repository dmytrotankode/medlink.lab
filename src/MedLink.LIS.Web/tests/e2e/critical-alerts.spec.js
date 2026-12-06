const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const PENDING = [
  { resultId: 'r-k-1', orderTestId: 'ot-k-1', orderId: 'o-1', orderNumber: '2611-000901', patientName: 'Критична О. П.', testCode: 'K', testName: 'Калій', value: 7.9, unit: 'ммоль/л', flag: 'CRIT_HIGH', enteredAt: '2026-11-23T08:00:00Z' },
  { resultId: 'r-na-1', orderTestId: 'ot-na-1', orderId: 'o-2', orderNumber: '2611-000902', patientName: 'Критичний І. В.', testCode: 'NA', testName: 'Натрій', value: 170, unit: 'ммоль/л', flag: 'CRIT_HIGH', enteredAt: '2026-11-23T07:00:00Z' }
];

test('критичні без дзвінка: час до ескалації та ескалацію видно біля результату', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/panic/pending': PENDING,
    '/api/v1/lab/critical-alerts': { enabled: true, escalationMinutes: 45, items: [
      { id: 'a-1', resultId: 'r-k-1', orderTestId: 'ot-k-1', status: 'OPEN', minutesToEscalation: 12, doctorName: 'Іванчук М.П.', note: null },
      { id: 'a-2', resultId: 'r-na-1', orderTestId: 'ot-na-1', status: 'ESCALATED', escalatedAt: '2026-11-23T07:45:00Z', escalatedTo: [], note: 'Лікаря-направника в картках співробітників немає' }
    ] }
  } });
  const asked = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === '/api/v1/lab/critical-alerts') asked.push(u.searchParams.get('status')); });
  await page.goto('/laboratory/validation');
  await page.getByRole('tab', { name: /Критичні без сповіщення/ }).click();
  await expect(page.getByTestId('criticalAlertInfo')).toContainText('за 45 хв — ескалація завідувачу КДЛ');
  await expect(page.getByTestId('alert-K')).toContainText('Ескалація через 12 хв');
  await expect(page.getByTestId('alert-NA')).toContainText('Ескальовано завідувачу');
  expect(asked).toContain('OPEN,ESCALATED');
});

test('сповіщення вимкнено: на вкладці критичних — лише дзвінок і журнал', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/panic/pending': PENDING,
    '/api/v1/lab/critical-alerts': { enabled: false, escalationMinutes: 30, items: [] }
  } });
  await page.goto('/laboratory/validation?tab=panic');
  await expect(page).toHaveURL(/tab=panic/);
  await expect(page.getByTestId('criticalAlertInfo')).toContainText('Автоматичні сповіщення лікарю про критичне вимкнено');
  await expect(page.getByTestId('alert-K')).toHaveCount(0);
});

test('налаштування: сповіщення про критичні, строк ескалації і скидання завідувача зберігаються', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', criticalNotifyEnabled: false, criticalEscalationMinutes: 30, criticalEscalationEmployeeId: null, reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await expect(page.getByTestId('settingsCriticalMinutes')).toBeDisabled();
  await page.getByTestId('settingsCriticalNotify').click();
  await page.getByTestId('settingsCriticalMinutes').fill('15');
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect([puts[0].criticalNotifyEnabled, puts[0].criticalEscalationMinutes, puts[0].criticalEscalationEmployeeId]).toEqual([true, 15, '']);
});
