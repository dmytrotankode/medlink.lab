const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const EMPLOYEES = [{ id: 'emp-tech', fullName: 'Лаборант Тестовий' }, { id: 'emp-doc', fullName: 'Лікар Тестовий' }];
const COMPETENCIES = [
  { id: 'c-1', employeeId: 'emp-tech', employeeName: 'Лаборант Тестовий', kind: 'TEST', targetCode: 'GLU', assessedAt: '2025-01-10T00:00:00Z', validUntil: '2026-01-10T00:00:00Z', isActive: true, isValid: false },
  { id: 'c-2', employeeId: 'emp-tech', employeeName: 'Лаборант Тестовий', kind: 'ANALYZER', targetCode: 'BS-240', assessedAt: '2026-06-01T00:00:00Z', validUntil: null, isActive: true, isValid: true }
];
const SOPS = [
  { id: 'sop-1', code: 'SOP-CRIT', title: 'Критичні значення', version: '1.0', status: 'ARCHIVED', targetKind: 'SCREEN', targetCode: 'validation' },
  { id: 'sop-2', code: 'SOP-CRIT', title: 'Критичні значення (ред. 2)', version: '2.0', status: 'DRAFT', targetKind: 'SCREEN', targetCode: 'validation' }
];

function registryApi () {
  return {
    '/api/v1/lab/context/employees': EMPLOYEES,
    '/api/v1/lab/competencies': COMPETENCIES,
    '/api/v1/lab/sops': SOPS,
    '/api/v1/lab/patients/merges': [],
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', competencyCheckMode: 'STRICT', reportTemplates: {} }
  };
}

test('сторінка «Якість і персонал»: допуски, надання допуску й затвердження нової версії СОП', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: registryApi() });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST') posts.push({ path: new URL(r.url()).pathname, body: r.postDataJSON() }); });
  await page.goto('/laboratory/quality');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Якість і персонал');
  const table = page.getByTestId('competencyTable');
  await expect(table).toContainText('GLU');
  await expect(table).toContainText('Прострочений');
  await expect(table).toContainText('безстроково');
  await expect(page.getByTestId('qualityPage')).toContainText('лише з чинним допуском');
  await expect(page.getByTestId('tab-merge')).toBeVisible();

  await page.getByTestId('competencyAdd').click();
  await page.getByTestId('competencyEmployee').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Лаборант Тестовий' }).click();
  await page.getByTestId('competencyTarget').fill('ALT');
  await page.getByTestId('competencySave').click();
  await expect.poll(() => posts.filter(p => p.path === '/api/v1/lab/competencies').length).toBe(1);
  const grant = posts.find(p => p.path === '/api/v1/lab/competencies').body;
  expect([grant.employeeId, grant.kind, grant.targetCode, grant.validUntil]).toEqual(['emp-tech', 'TEST', 'ALT', null]);

  await page.getByTestId('tab-sops').click();
  const sops = page.getByTestId('sopTable');
  await expect(sops).toContainText('Архів');
  await expect(sops).toContainText('Чернетка');
  await sops.getByTestId('sopActivate-2.0').click();
  await expect.poll(() => posts.some(p => p.path === '/api/v1/lab/sops/sop-2/activate')).toBe(true);
});

test('без права надання допуску кнопки недоступні, вкладки об\'єднання немає; без права перегляду — «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { CompetenciesRead: 2, SopsRead: 2, SopsForScreenRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: registryApi() });
  await page.goto('/laboratory/quality');
  await expect(page.getByTestId('competencyTable')).toContainText('GLU');
  await expect(page.getByTestId('competencyAdd')).toBeDisabled();
  await expect(page.getByTestId('tab-merge')).toHaveCount(0);
  await page.getByTestId('tab-sops').click();
  await expect(page.getByTestId('sopAdd')).toBeDisabled();
  await expect(page.getByTestId('sopActivate-2.0')).toBeDisabled();

  await page.unrouteAll({ behavior: 'ignoreErrors' });
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: registryApi() });
  await page.goto('/laboratory/quality');
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Якість і персонал');
});

test('об\'єднання карток з різними ІПН вимагає окремого підтвердження', async ({ page }) => {
  const preview = {
    source: { id: 'p-dup', caption: 'Різноіпн Анна', ipn: '2100000001' }, target: { id: 'p-main', caption: 'Різноіпн Анна', ipn: '2200000002' },
    moves: { orders: 2, results: 3, consents: 1 }, ipnDiffers: true, warnings: ['У картках різні ІПН — можливо, це різні люди. Об\'єднання можливе лише з окремим підтвердженням.'], irreversible: true
  };
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    ...registryApi(),
    '/api/v1/lab/patients': { items: [{ id: 'p-dup', fullName: 'Різноіпн Анна', birthDate: '1979-03-03' }, { id: 'p-main', fullName: 'Різноіпн Анна Головна', birthDate: '1979-03-03' }], total: 2 },
    '/api/v1/lab/patients/p-dup/merge-preview': preview
  } });
  const merges = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/patients/p-dup/merge') merges.push(r.postDataJSON()); });
  await page.goto('/laboratory/quality?tab=merge');
  await page.getByTestId('mergeSource').locator('input').fill('Різ');
  await page.locator('.q-menu .q-item').filter({ hasText: /^Різноіпн Анна ·/ }).click();
  await expect(page.locator('.q-menu')).toHaveCount(0);
  await page.getByTestId('mergeTarget').locator('input').fill('Різ');
  const mainOption = page.locator('.q-menu .q-item').filter({ hasText: 'Головна' });
  await expect(mainOption).toBeVisible();
  await mainOption.click();
  await expect(page.getByTestId('mergeTarget').first()).toContainText('Головна');
  await page.getByTestId('mergePreview').click();
  const box = page.getByTestId('mergePreviewBox');
  await expect(box).toContainText('Замовлень');
  await expect(box).toContainText('різні ІПН');
  await page.getByTestId('mergeReason').fill('Перевірено паспорт');
  await page.getByTestId('mergeConfirm').click();
  await expect(page.getByTestId('mergeRun')).toBeDisabled();
  await page.getByTestId('mergeIpnConfirm').click();
  await expect(page.getByTestId('mergeRun')).toBeEnabled();
  await page.getByTestId('mergeRun').click();
  await expect.poll(() => merges.length).toBe(1);
  expect([merges[0].targetId, merges[0].reason, merges[0].confirm, merges[0].confirmDifferentIpn]).toEqual(['p-main', 'Перевірено паспорт', true, true]);
});

test('кнопка «СОП» на валідації: нова версія не ознайомлена, ознайомлення фіксується', async ({ page }) => {
  let acknowledged = false;
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: registryApi() });
  await page.route('**/api/v1/lab/sops/for-screen/validation*', route => route.fulfill({ json: {
    screen: 'validation', total: 1, notAcknowledged: acknowledged ? 0 : 1,
    items: [{ id: 'sop-2', code: 'SOP-CRIT', title: 'Критичні значення (ред. 2)', version: '2.0', targetKind: 'SCREEN', targetCode: 'validation', acknowledged, acknowledgedAt: acknowledged ? '2026-11-23T10:00:00Z' : null }]
  } }));
  await page.route('**/api/v1/lab/sops/sop-2/acknowledge', route => { acknowledged = true; return route.fulfill({ json: { sopId: 'sop-2', acknowledged: true } }); });
  await page.goto('/laboratory/validation');
  const button = page.getByTestId('sopButton');
  await expect(button).toContainText('1');
  await button.click();
  const dialog = page.getByTestId('sopDialog');
  await expect(dialog).toContainText('SOP-CRIT');
  await expect(dialog).toContainText('версія 2.0');
  await dialog.getByTestId('sopAck-SOP-CRIT').click();
  await expect(dialog).toContainText('Ознайомлено');
  expect(acknowledged).toBe(true);
});

test('прострочений допуск: повідомлення веде до «Допуски персоналу»', async ({ page }) => {
  const row = { orderTestId: 'ot-glu-1', orderId: 'o-glu-1', orderNumber: '2611-000999', barcode: '1000000031', patientName: 'Допускова О. П.', testCode: 'GLU', testName: 'Глюкоза', value: '5.1', numericValue: 5.1, unit: 'ммоль/л', flag: 'NORMAL', status: 'NEEDS_REVIEW', orderStatus: 'IN_PROGRESS', allowedActions: [] };
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: { ...registryApi(), '/api/v1/lab/worklist': { items: [row], total: 1 } } });
  await page.route('**/api/v1/lab/results/ot-glu-1/rerun', route => route.fulfill({ status: 409, json: { title: 'Конфлікт стану', status: 409, detail: 'Верифікація неможлива: допуск до показника GLU закінчився 10.01.2026.', code: 'COMPETENCY_EXPIRED' } }));
  await page.goto('/laboratory/workstation');
  await page.getByRole('row').filter({ hasText: 'Глюкоза' }).locator('button').filter({ hasText: 'replay' }).click();
  await page.getByTestId('rerunDialog').getByTestId('rerunConfirm').click();
  const note = page.locator('.q-notification').filter({ hasText: 'допуск до показника GLU' });
  await expect(note).toBeVisible();
  await note.getByRole('button', { name: 'Допуски персоналу' }).click();
  await expect(page).toHaveURL(/\/laboratory\/quality/);
  await expect(page.getByTestId('qualityPage')).toBeVisible();
});
