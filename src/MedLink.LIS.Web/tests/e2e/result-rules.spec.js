const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const BASE = {
  orderId: 'o-1', patientName: 'Правилова О. П.', patientAgeGender: '46 р., Ж', testName: 'Глюкоза', unit: 'ммоль/л', flag: 'NORMAL', allowedActions: []
};
const NOT_RECEIVED = { ...BASE, orderTestId: 'ot-nr', orderNumber: '2611-000501', barcode: '1000000501', testCode: 'GLU', value: null, status: 'PENDING', orderStatus: 'COLLECTED' };
const RECEIVED = { ...BASE, orderTestId: 'ot-rc', orderNumber: '2611-000502', barcode: '1000000502', testCode: 'CRE', testName: 'Креатинін', value: null, status: 'PENDING', orderStatus: 'RECEIVED' };
const RESULTED = { ...BASE, orderTestId: 'ot-rs', orderNumber: '2611-000503', barcode: '1000000503', testCode: 'UREA', testName: 'Сечовина', value: '5.1', numericValue: 5.1, status: 'RESULTED', orderStatus: 'IN_PROGRESS' };

function api (rows) {
  return { '/api/v1/lab/worklist': { items: rows, total: rows.length }, '/api/v1/lab/worklist/pending-review': rows.filter(r => r.status === 'RESULTED') };
}

const TECH_RIGHTS = { hasFullRights: false, operationRights: { ResultsRead: 2, OrderTestEnterResult: 2, OrderTestEditResult: 2, OrderTestRerun: 2, OrderTestReject: 2 } };

test('проба не прийнята: введення результату недоступне з поясненням «ще не прийнято»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api([NOT_RECEIVED, RECEIVED]) });
  await page.goto('/laboratory/workstation');
  const notReceived = page.getByRole('row').filter({ hasText: '2611-000501' });
  await expect(notReceived.getByTestId('row-edit')).toBeDisabled();
  await notReceived.getByTestId('row-edit').hover({ force: true });
  await expect(page.getByText('Направлення 2611-000501 ще не прийнято в лабораторії')).toBeVisible();
  const received = page.getByRole('row').filter({ hasText: '2611-000502' });
  await expect(received.getByTestId('row-edit')).toBeEnabled();

  await notReceived.getByText('Глюкоза').dblclick();
  await expect(page.locator('.q-notification').filter({ hasText: 'ще не прийнято' })).toBeVisible();
  await expect(page.getByTestId('inlineInput')).toHaveCount(0);

  await notReceived.getByText('Глюкоза').click();
  await expect(page.getByTestId('detailEdit')).toBeDisabled();
});

test('без права верифікації кнопки верифікації недоступні, а за правилом клініки лаборант верифікує', async ({ page }) => {
  await signedIn(page, { rights: TECH_RIGHTS, labRole: 'LAB_TECHNICIAN', clinic: { modules: {}, requireDoctorVerification: true }, api: api([RESULTED]) });
  await page.goto('/laboratory/workstation');
  const row = page.getByRole('row').filter({ hasText: '2611-000503' });
  await expect(row.getByTestId('row-verify')).toBeDisabled();
  await expect(row.getByTestId('row-edit')).toBeEnabled();
  await expect(row.getByTestId('row-delete')).toBeDisabled();
  await row.getByText('Сечовина').click();
  await expect(page.getByTestId('detailVerify')).toBeDisabled();
  await expect(page.getByTestId('wsAutoverify')).toBeDisabled();

  await page.unrouteAll({ behavior: 'ignoreErrors' });
  await signedIn(page, { rights: TECH_RIGHTS, labRole: 'LAB_TECHNICIAN', clinic: { modules: {}, requireDoctorVerification: false }, api: api([RESULTED]) });
  await page.goto('/laboratory/workstation');
  await expect(page.getByRole('row').filter({ hasText: '2611-000503' }).getByTestId('row-verify')).toBeEnabled();
});

test('на екрані валідації дії недоступні без відповідних прав', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ResultsRead: 2, OrderTestEditResult: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {}, requireDoctorVerification: true }, api: { '/api/v1/lab/worklist': { items: [RESULTED], total: 1 } } });
  await page.goto('/laboratory/validation');
  await expect(page.getByTestId('verify-UREA')).toBeDisabled();
  await expect(page.getByTestId('edit-UREA')).toBeEnabled();
  await expect(page.getByTestId('rerun-UREA')).toBeDisabled();
  await expect(page.getByTestId('reject-UREA')).toBeDisabled();

  await page.unrouteAll({ behavior: 'ignoreErrors' });
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: { '/api/v1/lab/worklist': { items: [RESULTED], total: 1 } } });
  await page.goto('/laboratory/validation');
  await expect(page.getByTestId('verify-UREA')).toBeEnabled();
  await expect(page.getByTestId('rerun-UREA')).toBeEnabled();
  await expect(page.getByTestId('reject-UREA')).toBeEnabled();
});
