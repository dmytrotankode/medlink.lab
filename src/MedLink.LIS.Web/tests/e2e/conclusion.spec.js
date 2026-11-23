const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a265000-0000-4000-8000-000000000001';
const TPL_ID = '0a265000-0000-4000-8000-000000000101';
const TEMPLATE = { id: TPL_ID, code: 'CT-ZAK', name: 'Клінічний аналіз крові: норма', text: 'Показники в межах референтних значень.', profileId: null, profileName: null, serviceName: null, isActive: true };
const ORDER = {
  id: ORDER_ID, orderNumber: '2611-265001', status: 'RELEASED', ehealthStatus: 'READY_TO_SIGN', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [],
  patient: { id: 'p1', fullName: 'Висновкова Ольга', lastName: 'Висновкова', firstName: 'Ольга', gender: 'F' }, tests: [], samples: []
};
const CONCLUSION = {
  orderId: ORDER_ID, enabled: true, locked: false, ehealthStatus: 'READY_TO_SIGN', source: 'AUTO', sourceName: 'Автоматично з результатів', text: null,
  autoText: 'Лабораторне дослідження №2611-265001: 1 показників, критичних: 0', effectiveText: 'Лабораторне дослідження №2611-265001: 1 показників, критичних: 0',
  templateId: null, indicatorCodes: [], performer: { id: null, name: null, auto: true }, interpreter: { id: null, name: null, auto: true },
  defaultInterpreter: { id: 'e1', name: 'Тестовий співробітник' },
  indicators: [{ code: 'GLU', name: 'Глюкоза', hasResult: true, line: 'Глюкоза: 5 ммоль/л (3.9–6.1)' }], templates: [TEMPLATE]
};

test('шаблони висновку: адміністратор створює шаблон', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/conclusion-templates': [TEMPLATE]
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/conclusion-templates')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/conclusion-templates');
  await expect(page.getByTestId('conclTpl-CT-ZAK')).toContainText('Клінічний аналіз крові: норма');
  await expect(page.getByTestId('conclTplReadOnly')).toHaveCount(0);
  await page.getByTestId('conclTplNew').click();
  await page.getByTestId('conclTplName').fill('Загальний аналіз сечі');
  await page.getByTestId('conclTplText').fill('Без суттєвих відхилень.');
  await page.getByTestId('conclTplSave').click();
  await expect(page.locator('.q-notification')).toContainText('Шаблон створено');
  expect(posts).toEqual([{ name: 'Загальний аналіз сечі', code: null, text: 'Без суттєвих відхилень.', profileId: '', isActive: true }]);
});

test('шаблони висновку: лаборант лише переглядає', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ConclusionTemplatesRead: 2, OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: {
    '/api/v1/lab/conclusion-templates': [TEMPLATE]
  } });
  await page.goto('/laboratory/conclusion-templates');
  await expect(page.getByTestId('conclTpl-CT-ZAK')).toBeVisible();
  await expect(page.getByTestId('conclTplReadOnly')).toBeVisible();
  await expect(page.getByTestId('conclTplNew')).toHaveCount(0);
  await expect(page.getByTestId('conclTplEdit-CT-ZAK')).toHaveCount(0);
});

test('шаблони висновку: профіль без права перегляду бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LOGISTICS_COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/conclusion-templates');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});

test('картка замовлення: «Висновок звіту» підставляє шаблон і зберігає висновок', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    [`/api/v1/lab/orders/${ORDER_ID}`]: ORDER, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    [`/api/v1/lab/orders/${ORDER_ID}/ehealth/status`]: { status: 'READY_TO_SIGN', label: 'Готово до підпису', problems: [], outbox: [], submissions: [] },
    '/api/v1/lab/ehealth/session': { level: 'L2', mode: 'MOCK' },
    [`/api/v1/lab/orders/${ORDER_ID}/ehealth/conclusion`]: CONCLUSION,
    '/api/v1/lab/context/employees': [{ id: 'e1', fullName: 'Тестовий співробітник', position: 'Лікар-лаборант' }]
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && r.url().includes('/ehealth/conclusion')) puts.push(r.postDataJSON()); });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await page.getByTestId('ehealthConclusion').click();
  await expect(page.getByTestId('conclusionDialog')).toBeVisible();
  await expect(page.getByTestId('conclusionSource')).toContainText('Автоформування');
  await page.getByTestId('conclusionPickTemplate').click();
  await page.getByTestId('conclusionTpl-CT-ZAK').click();
  await expect(page.getByTestId('conclusionSource')).toContainText('Шаблон');
  await page.getByTestId('conclusionSave').click();
  await expect(page.locator('.q-notification')).toContainText('Висновок збережено');
  expect(puts).toEqual([{ performerEmployeeId: '', interpreterEmployeeId: '', source: 'TEMPLATE', text: 'Показники в межах референтних значень.', templateId: TPL_ID }]);
});

test('налаштування: момент публікації, поступова видача і ручний висновок зберігаються', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', resultPublishOn: 'RELEASED', progressiveRelease: true, conclusionTemplatesEnabled: true, reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await page.getByTestId('settingsResultPublishOn').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Підписано (після підпису КЕП)' }).click();
  await page.getByTestId('settingsProgressiveRelease').click();
  await page.getByTestId('settingsConclusionTemplates').click();
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect([puts[0].resultPublishOn, puts[0].progressiveRelease, puts[0].conclusionTemplatesEnabled]).toEqual(['SIGNED', false, false]);
});

test('картка замовлення: відправлений звіт — висновок заблоковано', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    [`/api/v1/lab/orders/${ORDER_ID}`]: { ...ORDER, ehealthStatus: 'COMPLETED' }, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    [`/api/v1/lab/orders/${ORDER_ID}/ehealth/status`]: { status: 'COMPLETED', label: 'Погашено', problems: [], outbox: [], submissions: [] },
    '/api/v1/lab/ehealth/session': { level: 'L2', mode: 'MOCK' },
    [`/api/v1/lab/orders/${ORDER_ID}/ehealth/conclusion`]: { ...CONCLUSION, locked: true, ehealthStatus: 'COMPLETED' }
  } });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await page.getByTestId('ehealthConclusion').click();
  await expect(page.getByTestId('conclusionLocked')).toBeVisible();
  await expect(page.getByTestId('conclusionSave')).toBeDisabled();
});
