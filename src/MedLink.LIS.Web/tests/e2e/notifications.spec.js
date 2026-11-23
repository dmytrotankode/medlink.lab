const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ITEMS = {
  items: [
    { id: 'n1', patientName: 'Сповіщена Олена', orderId: 'o1', orderNumber: '2611-245001', channel: 'EMAIL', channelLabel: 'Електронна пошта', recipientMasked: 'o***@example.org', status: 'SENT', statusLabel: 'Надіслано', attempts: 1, createdOn: '2026-11-23T08:00:00Z', canRetry: false },
    { id: 'n2', patientName: 'Сповіщена Олена', orderId: 'o1', orderNumber: '2611-245001', channel: 'SMS', channelLabel: 'SMS', status: 'FAILED', statusLabel: 'Помилка', attempts: 3, lastError: 'Шлюз повернув помилку 503', createdOn: '2026-11-23T08:01:00Z', canRetry: true }
  ],
  total: 2
};
const SUMMARY = { total: 2, byStatus: [{ status: 'QUEUED', label: 'У черзі', count: 0 }, { status: 'SENT', label: 'Надіслано', count: 1 }, { status: 'FAILED', label: 'Помилка', count: 1 }] };
const CHANNELS = [
  { channel: 'EMAIL', label: 'Електронна пошта', configured: true, enabled: true, state: 'READY', stateLabel: 'Працює', waiting: 0 },
  { channel: 'VIBER', label: 'Viber', configured: false, enabled: true, state: 'NOT_CONFIGURED', stateLabel: 'Не налаштовано', hint: 'Параметри підключення задаються адміністратором сервера в конфігурації.', waiting: 2 }
];
const MIS_STATUS = { configured: false, state: 'NOT_CONFIGURED', byStatus: [] };

test('сповіщення: лікар бачить чергу і повторює відправку', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { NotificationsRead: 2, NotificationRetry: 2, MisEventsRead: 2, OrdersRead: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    '/api/v1/lab/notifications': ITEMS, '/api/v1/lab/notifications/summary': SUMMARY, '/api/v1/lab/notifications/channels': CHANNELS,
    '/api/v1/lab/mis-events': { items: [], total: 0 }, '/api/v1/lab/mis-events/status': MIS_STATUS
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/notifications/')) posts.push(new URL(r.url()).pathname); });
  await page.goto('/laboratory/notifications');
  await expect(page.getByTestId('notifyTable')).toContainText('o***@example.org');
  await expect(page.getByTestId('notifyCount-FAILED')).toHaveText('1');
  await expect(page.getByTestId('notifyRunNow')).toHaveCount(0);
  await expect(page.getByTestId('notifyRetry-n1')).toHaveCount(0);
  await page.getByTestId('notifyRetry-n2').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toBe('/api/v1/lab/notifications/n2/retry');
  await page.getByTestId('notifyTabMis').click();
  await expect(page.getByTestId('misNotConfigured')).toBeVisible();
  await page.getByTestId('notifyTabChannels').click();
  await expect(page.getByTestId('channel-VIBER')).toContainText('очікує налаштування: 2');
  await expect(page.getByTestId('channelToggle-EMAIL')).toHaveClass(/disabled/);
});

test('сповіщення: адміністратор обробляє чергу і вимикає канал', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/notifications': ITEMS, '/api/v1/lab/notifications/summary': SUMMARY, '/api/v1/lab/notifications/channels': CHANNELS,
    '/api/v1/lab/mis-events': { items: [], total: 0 }, '/api/v1/lab/mis-events/status': MIS_STATUS,
    '/api/v1/lab/notifications/run': { notifications: 1, misEvents: 0 }
  } });
  const calls = [];
  page.on('request', r => { if (['POST', 'PUT'].includes(r.method()) && r.url().includes('/notifications')) calls.push({ method: r.method(), path: new URL(r.url()).pathname, body: r.postData() ? r.postDataJSON() : null }); });
  await page.goto('/laboratory/notifications');
  await page.getByTestId('notifyRunNow').click();
  await expect.poll(() => calls.length).toBe(1);
  await page.getByTestId('notifyTabChannels').click();
  await page.getByTestId('channelToggle-EMAIL').click();
  await expect.poll(() => calls.length).toBe(2);
  expect(calls).toEqual([
    { method: 'POST', path: '/api/v1/lab/notifications/run', body: null },
    { method: 'PUT', path: '/api/v1/lab/notifications/channels/EMAIL', body: { enabled: false } }
  ]);
});

test('сповіщення: лаборант без права бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  await page.goto('/laboratory/notifications');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});
