const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const REG_ID = '0a273000-0000-4000-8000-000000000001';
const SHIFT_ID = '0a273000-0000-4000-8000-000000000011';
const RECEIPT_ID = '0a273000-0000-4000-8000-000000000021';
const REGISTER = { id: REG_ID, code: 'K1', name: 'Каса прийому', fiscalMode: 'PRRO', fiscalNumber: '4000123456', adapterCode: 'MANUAL', isActive: true, openShift: null };
const OPEN_REGISTER = { ...REGISTER, openShift: { id: SHIFT_ID, number: 'SH-K1-0001', openedAt: '2026-11-23T08:00:00Z', openingCash: 500 } };
const RECEIPT = { id: RECEIPT_ID, paymentId: 'p1', receiptNumber: 'Q-2611-00001', registerId: REG_ID, shiftId: SHIFT_ID, kind: 'SALE', amount: 50, method: 'CASH', status: 'PENDING', fiscalNumber: null };
const CASHIER = { PreauthRead: 2, CashRead: 2, CashShiftOpen: 2, CashShiftClose: 2, FiscalReceiptConfirm: 2, FiscalReceiptFail: 2, FiscalReceiptRetry: 2, FinanceExportCreate: 2, FinanceExportMarkSent: 2, FinanceExportConfirm: 2, OrdersRead: 2 };

test('каса: касир відкриває зміну', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: CASHIER }, labRole: 'REGISTRAR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/cash/registers': [REGISTER],
    '/api/v1/lab/cash/adapters': [{ code: 'MANUAL', caption: 'Вручну (чек на пристрої, номер вносить касир)' }],
    [`/api/v1/lab/cash/registers/${REG_ID}/shifts`]: { id: SHIFT_ID, number: 'SH-K1-0001', status: 'OPEN' }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/shifts')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance?tab=cash');
  await expect(page.getByTestId('registerTable')).toContainText('Каса прийому');
  await expect(page.getByTestId('registerTable')).toContainText('зміну не відкрито');
  await expect(page.getByTestId('registerAdd')).toHaveCount(0);
  await page.getByTestId('shiftOpen').click();
  await page.getByTestId('openingCash').fill('500');
  await page.getByTestId('shiftOpenSave').click();
  await expect(page.locator('.q-notification')).toContainText('Зміну відкрито');
  expect(posts).toEqual([{ openingCash: 500 }]);
});

test('каса: касир вносить фіскальний номер чека', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: CASHIER }, labRole: 'PHLEBOTOMIST', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/cash/registers': [OPEN_REGISTER],
    '/api/v1/lab/cash/fiscal-receipts': [RECEIPT],
    [`/api/v1/lab/cash/fiscal-receipts/${RECEIPT_ID}/confirm`]: { id: RECEIPT_ID, status: 'FISCALIZED', fiscalNumber: '1234567890' }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/confirm')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance?tab=cash');
  await expect(page.getByTestId('registerTable')).toContainText('SH-K1-0001');
  await expect(page.getByTestId('receiptTable')).toContainText('Очікує фіскалізації');
  await page.getByTestId('receiptTable').getByRole('button', { name: 'Внести фіскальний номер' }).click();
  await page.locator('.q-dialog input').fill('1234567890');
  await page.locator('.q-dialog').getByRole('button', { name: 'Підтвердити' }).click();
  await expect(page.locator('.q-notification')).toContainText('Збережено');
  expect(posts).toEqual([{ fiscalNumber: '1234567890' }]);
});

test('каса: пакет передачі у фінмодуль за період', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: CASHIER }, labRole: 'REGISTRAR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/finance/exports': [{ id: 'e1', number: 'FX-2611-0001', periodFrom: '2026-11-22T00:00:00Z', periodTo: '2026-11-23T00:00:00Z', status: 'READY', chargesCount: 2, paymentsCount: 3, chargesAmount: 200, paymentsAmount: 150 }]
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === '/api/v1/lab/finance/exports') posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance?tab=cash');
  await expect(page.getByTestId('exportTable')).toContainText('FX-2611-0001');
  await expect(page.getByTestId('exportTable')).toContainText('Готовий');
  await expect(page.getByRole('button', { name: 'Скасувати пакет' })).toHaveCount(0);
  await page.getByTestId('exportCreate').click();
  await expect(page.locator('.q-notification')).toContainText('Пакет передачі сформовано');
  expect(posts.length).toBe(1);
  expect(Object.keys(posts[0]).sort()).toEqual(['from', 'to']);
});

test('каса: профіль лише з правом каси бачить сторінку фінансів і тільки вкладку каси', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { CashRead: 2, OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/cash/registers': [REGISTER]
  } });
  await page.goto('/laboratory/finance');
  await expect(page.getByTestId('accessDenied')).toHaveCount(0);
  await expect(page.getByTestId('tab-cash')).toBeVisible();
  await expect(page.getByTestId('tab-preauth')).toHaveCount(0);
  await expect(page.getByTestId('registerTable')).toContainText('Каса прийому');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Фінанси');
});

test('адміністратор бачить кнопки нової каси і скасування пакета', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/cash/registers': [REGISTER],
    '/api/v1/lab/finance/exports': [{ id: 'e1', number: 'FX-2611-0001', periodFrom: '2026-11-22T00:00:00Z', periodTo: '2026-11-23T00:00:00Z', status: 'SENT', chargesCount: 0, paymentsCount: 1, chargesAmount: 0, paymentsAmount: 5 }]
  } });
  await page.goto('/laboratory/finance?tab=cash');
  await expect(page.getByTestId('registerAdd')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Скасувати пакет' })).toBeVisible();
});
