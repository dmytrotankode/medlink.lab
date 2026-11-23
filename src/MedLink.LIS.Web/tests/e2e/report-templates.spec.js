const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a242000-0000-4000-8000-000000000001';
const V1 = { id: '0a242000-0000-4000-8000-000000000101', variant: 'final', variantName: 'Основний бланк', version: 1, name: 'Основний бланк', title: null, headerNote: null, footerText: null, languages: 'uk', note: null, isActive: true };
const V2 = { id: '0a242000-0000-4000-8000-000000000102', variant: 'final', variantName: 'Основний бланк', version: 2, name: 'Двомовний', title: 'РЕЗУЛЬТАТИ (ТЕСТ)', headerNote: null, footerText: null, languages: 'uk,en', note: null, isActive: false };
const ORDER = {
  id: ORDER_ID, orderNumber: '2611-242001', status: 'RELEASED', orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [],
  patient: { id: 'p1', fullName: 'Бланкова Ірина', lastName: 'Бланкова', firstName: 'Ірина', gender: 'F' }, tests: [], samples: []
};
const ARCHIVE = [
  { id: 'a1', versionNo: 1, kind: 'ISSUED', language: 'uk', variant: 'final', amendsVersionNo: null, amendReason: null, contentHash: 'abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789', hasPdf: true, issuedAt: '2026-11-23T09:00:00Z', issuedBy: 'Лікар Тест', duplicatesPrinted: 0, isCurrent: false },
  { id: 'a2', versionNo: 2, kind: 'AMENDED', language: 'uk', variant: 'final', amendsVersionNo: 1, amendReason: 'Виправлено одиниці', contentHash: '1234567890abcdef1234567890abcdef1234567890abcdef1234567890abcdef', hasPdf: true, issuedAt: '2026-11-23T10:00:00Z', issuedBy: 'Лікар Тест', duplicatesPrinted: 1, isCurrent: true }
];

test('шаблони бланків: адміністратор створює і активує версію', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/report-templates': [V2, V1]
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/report-templates')) posts.push({ path: new URL(r.url()).pathname, body: r.postDataJSON() }); });
  await page.goto('/laboratory/report-templates');
  await expect(page.getByTestId('tplGroup-final')).toContainText('Двомовний');
  await expect(page.getByTestId('tplGroup-final')).toContainText('укр. + англ.');
  await expect(page.getByTestId('tplReadOnly')).toHaveCount(0);
  await page.getByTestId('tplNew-cito').click();
  await page.getByTestId('tplName').fill('Терміновий v1');
  await page.getByTestId('tplTitle').fill('ТЕРМІНОВО');
  await page.getByTestId('tplSave').click();
  await expect(page.locator('.q-notification')).toContainText('Нову версію бланка створено');
  await page.getByTestId(`tplActivate-${V2.id}`).click();
  await expect.poll(() => posts.length).toBe(2);
  expect(posts[0]).toEqual({ path: '/api/v1/lab/report-templates', body: { variant: 'cito', name: 'Терміновий v1', title: 'ТЕРМІНОВО', headerNote: null, footerText: null, languages: 'uk', note: null, activate: false } });
  expect(posts[1].path).toBe(`/api/v1/lab/report-templates/${V2.id}/activate`);
});

test('шаблони бланків: лаборант лише переглядає', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ReportTemplatesRead: 2, OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: {
    '/api/v1/lab/report-templates': [V2, V1]
  } });
  await page.goto('/laboratory/report-templates');
  await expect(page.getByTestId('tplGroup-final')).toContainText('Основний бланк');
  await expect(page.getByTestId('tplReadOnly')).toBeVisible();
  await expect(page.getByTestId('tplNew-final')).toHaveCount(0);
  await expect(page.getByTestId(`tplEdit-${V1.id}`)).toHaveCount(0);
  await expect(page.getByTestId(`tplActivate-${V2.id}`)).toHaveCount(0);
});

test('шаблони бланків: профіль без права перегляду бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} } });
  await page.goto('/laboratory/report-templates');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});

test('картка замовлення: мова бланка і архів виданих бланків', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    [`/api/v1/lab/orders/${ORDER_ID}`]: ORDER, [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    [`/api/v1/lab/orders/${ORDER_ID}/report`]: '<html><body>LABORATORY TEST RESULTS</body></html>',
    [`/api/v1/lab/orders/${ORDER_ID}/report/archive`]: ARCHIVE
  } });
  const reports = [];
  page.on('request', r => { const u = new URL(r.url()); if (u.pathname === `/api/v1/lab/orders/${ORDER_ID}/report`) reports.push(u.searchParams.get('lang')); });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await page.getByTestId('reportVariant').click();
  await page.getByTestId('reportLang-en').click();
  await expect.poll(() => reports.length).toBe(1);
  expect(reports[0]).toBe('en');
  await page.keyboard.press('Escape');
  await page.getByTestId('reportVariant').click();
  await page.getByTestId('reportArchive').click();
  await expect(page.getByTestId('archiveDialog')).toContainText('Перша видача');
  await expect(page.getByTestId('archiveDialog')).toContainText('Виправлений');
  await expect(page.getByTestId('archiveDialog')).toContainText('Виправлено одиниці');
  await expect(page.getByTestId('archiveDialog')).toContainText('abcdef012345');
});

test('налаштування: мова бланка за замовчуванням зберігається', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', reportLanguage: 'uk', reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await page.getByTestId('settingsReportLanguage').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Двомовний (укр. / англ.)' }).click();
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0].reportLanguage).toBe('both');
});
