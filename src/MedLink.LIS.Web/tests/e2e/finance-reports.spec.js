const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const PERFORMER_ID = '0a274000-0000-4000-8000-000000000001';
const INVOICE_ID = '0a274000-0000-4000-8000-000000000011';
const MANAGER = { FinanceReportsRead: 2, PerformerSettlementsRead: 2, PerformerInvoiceCreate: 2, PerformerInvoiceReconcile: 2, PerformerInvoiceResolve: 2, PerformerInvoicePay: 2, PerformerInvoiceCancel: 2, PerformerEvaluationSave: 2, OrdersRead: 2 };
const REVENUE = {
  groupBy: 'payer', rows: [{ key: 'k1', label: 'ПрАТ Страхова', orders: 1, lines: 1, amount: 100, payerAmount: 100, patientAmount: 0 }],
  totals: { orders: 1, amount: 100, payerAmount: 100, patientAmount: 0 }, received: { cash: 0, card: 20, transfer: 0, refunds: 0, net: 20 }
};
const RECEIVABLES = {
  rows: [{ payerId: 'p1', payerName: 'Страхова звітів', invoiced: 100, paid: 0, outstanding: 100, age0_30: 0, age31_60: 100, age61_90: 0, age90plus: 0, notInvoiced: 0 }],
  patientDebt: { orders: 1, amount: 30 }
};
const MARGIN = { reagentCostIncluded: false, totals: { revenue: 150, sendOutCost: 30, margin: 120, marginPct: 80 }, byService: [], byPerformer: [] };
const DISPUTED = { id: INVOICE_ID, performerId: PERFORMER_ID, performerName: 'Зовнішня лабораторія', number: 'INV-2', invoiceDate: '2026-11-23T08:00:00Z', amount: 87, status: 'DISPUTED', expectedAmount: 30, difference: 57, reconciledAt: '2026-11-23T09:00:00Z', linesCount: 3 };

test('фінансові звіти: дебіторка за строками, борг пацієнтів і маржа', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: MANAGER }, labRole: 'LAB_DOCTOR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/finance/reports/revenue': REVENUE, '/api/v1/lab/finance/reports/receivables': RECEIVABLES, '/api/v1/lab/finance/reports/margin': MARGIN
  } });
  await page.goto('/laboratory/finance');
  await expect(page.getByTestId('tab-preauth')).toHaveCount(0);
  await expect(page.getByTestId('tab-cash')).toHaveCount(0);
  await expect(page.getByTestId('tab-reports')).toBeVisible();
  await expect(page.getByTestId('revenueTable')).toContainText('ПрАТ Страхова');
  await expect(page.getByTestId('receivablesTable')).toContainText('31–60');
  await expect(page.getByTestId('receivablesTable')).toContainText('Страхова звітів');
  await expect(page.locator('body')).toContainText('Борг пацієнтів у касі: 1 замовлень на 30.00 грн.');
  await expect(page.getByTestId('marginTotals')).toContainText('120.00');
});

test('рахунки лабораторій: рахунок з розбіжністю не оплачується, розбіжність приймається з причиною', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: MANAGER }, labRole: 'LAB_DOCTOR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/performer-invoices': [DISPUTED],
    '/api/v1/lab/performer-settlements': { rows: [{ performerId: PERFORMER_ID, performerName: 'Зовнішня лабораторія', items: 3, byRegistry: 90, billed: 87, paid: 0, outstanding: 87, disputed: 1, notYetBilled: 60 }] },
    [`/api/v1/lab/performer-invoices/${INVOICE_ID}/resolve`]: { ...DISPUTED, status: 'RECONCILED', resolveReason: 'Акт розбіжностей №4' }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/resolve')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance?tab=settlements');
  await expect(page.getByTestId('settleTable')).toContainText('Зовнішня лабораторія');
  await expect(page.getByTestId('invoiceTable')).toContainText('Розбіжності');
  await expect(page.getByTestId('invoiceTable').getByRole('button', { name: 'Оплатити' })).toHaveCount(0);
  await page.getByTestId('invoiceTable').getByRole('button', { name: 'Прийняти розбіжність' }).click();
  await page.locator('.q-dialog input').fill('Акт розбіжностей №4');
  await page.locator('.q-dialog').getByRole('button', { name: 'Підтвердити' }).click();
  await expect(page.locator('.q-notification')).toContainText('Розбіжність прийнято');
  expect(posts).toEqual([{ reason: 'Акт розбіжностей №4' }]);
});

test('якість партнерів: щорічна оцінка зберігається з балами і рішенням', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: MANAGER }, labRole: 'LAB_DOCTOR', clinic: { modules: { finance: true } }, api: {
    '/api/v1/lab/performer-quality': [{ performerId: PERFORMER_ID, performerName: 'Зовнішня лабораторія', items: 3, tatAvgHours: 20, tatMedianHours: 20, onTimePct: 100, overdueOpen: 0, rejectRatePct: 0, discrepancyLines: 3, discrepancyAmount: 57 }],
    '/api/v1/lab/performer-evaluations': []
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/performer-evaluations')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/finance?tab=quality');
  await expect(page.getByTestId('qualityTable')).toContainText('Зовнішня лабораторія');
  await page.getByTestId('qualityTable').getByRole('button', { name: 'Оцінка' }).click();
  await page.getByTestId('evalSave').click();
  await expect(page.locator('.q-notification')).toContainText('Оцінку збережено');
  expect(posts.length).toBe(1);
  expect(posts[0]).toMatchObject({ performerId: PERFORMER_ID, tatScore: 4, qualityScore: 4, serviceScore: 4, priceScore: 4, decision: 'APPROVED' });
});

test('профіль без прав звітів не бачить вкладок звітів і рахунків лабораторій', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PreauthRead: 2, OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: { finance: true } } });
  await page.goto('/laboratory/finance?tab=reports');
  await expect(page.getByTestId('tab-preauth')).toBeVisible();
  await expect(page.getByTestId('tab-reports')).toHaveCount(0);
  await expect(page.getByTestId('tab-settlements')).toHaveCount(0);
  await expect(page.getByTestId('tab-quality')).toHaveCount(0);
  await expect(page.getByTestId('preauthTable')).toBeVisible();
});
