const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a260000-0000-4000-8000-000000000401';
const TASK_ID = '0a260000-0000-4000-8000-000000000501';

const SUBMISSIONS = {
  mode: 'MOCK',
  summary: { FAILED: 1 },
  notSent: [{ id: '0a260000-0000-4000-8000-000000000402', orderNumber: '2611-000402', patientName: 'Пацієнтка Друга', releasedAt: '2026-11-23T08:00:00Z' }],
  items: [{ id: TASK_ID, orderId: ORDER_ID, orderNumber: '2611-000401', patientName: 'Пацієнтка Перша', referralNumber: 'E-26-1', kind: 'SUBMIT_DR', kindLabel: 'Відправка звіту', status: 'FAILED', statusLabel: 'Потрібна дія', attempts: 1, lastError: 'ЕСОЗ відхилила пакет: Issued date must be in the past', canRetry: true, canCancel: true }]
};

const QUEUE = { total: 1, ready: 1, batchLimit: 100, serverSideSigning: true, signer: 'MOCK', simulated: true, items: [{ orderId: '0a260000-0000-4000-8000-000000000402', orderNumber: '2611-000402', patientName: 'Пацієнтка Друга', releasedAt: '2026-11-23T08:00:00Z', waitingDays: 0, ehealthLabel: 'ЕСОЗ: не надіслано', ready: true, problems: [] }] };

test('відправка в ЄСОЗ: задачу з помилкою повторюють з екрана, пачку підписують і ставлять у чергу', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    '/api/v1/lab/ehealth/submissions': SUBMISSIONS, '/api/v1/lab/ehealth/sign-queue': QUEUE,
    [`/api/v1/lab/ehealth/outbox/${TASK_ID}/retry`]: { id: TASK_ID, status: 'NEW' },
    '/api/v1/lab/ehealth/sign-queue/sign': { ok: 1, failed: 0, results: [{ orderId: '0a260000-0000-4000-8000-000000000402', ok: true }] }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/api/v1/lab/ehealth/')) posts.push({ url: new URL(r.url()).pathname, body: r.postData() ? r.postDataJSON() : null }); });
  await page.goto('/laboratory/ehealth');
  await expect(page.getByTestId(`ehealthStatus-${TASK_ID}`)).toContainText('Потрібна дія');
  await expect(page.getByTestId(`ehealthError-${TASK_ID}`)).toContainText('Issued date must be in the past');
  await page.getByTestId(`ehealthRetry-${TASK_ID}`).click();
  await expect(page.locator('.q-notification')).toContainText('Задачу повернуто в чергу');
  await page.getByTestId('ehealthQueueTable').locator('tbody .q-checkbox').first().click();
  await page.getByTestId('ehealthSignBatch').click();
  await expect(page.locator('.q-notification').filter({ hasText: 'Підписано й поставлено в чергу відправки: 1' })).toHaveCount(1);
  expect(posts.map(p => p.url)).toEqual([`/api/v1/lab/ehealth/outbox/${TASK_ID}/retry`, '/api/v1/lab/ehealth/sign-queue/sign']);
  expect(posts[1].body).toEqual({ orderIds: ['0a260000-0000-4000-8000-000000000402'] });
});

test('профіль без права перегляду відправок бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  await page.goto('/laboratory/ehealth');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});
