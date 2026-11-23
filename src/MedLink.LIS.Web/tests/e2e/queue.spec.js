const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const TENANT = '0a282000-0000-4000-8000-000000000001';
const SERVICE = { id: '0a282000-0000-4000-8000-000000000101', code: 'А', name: 'Забір крові', kind: 'BLOOD', slaMinutes: 15, sortOrder: 0, isActive: true };
const ROOM = { id: '0a282000-0000-4000-8000-000000000201', code: '3', name: 'Кабінет 3', serviceCodes: 'А', isActive: true };
const WAITING = { id: '0a282000-0000-4000-8000-000000000301', number: 'А-001', serviceCode: 'А', serviceName: 'Забір крові', priority: 'NORMAL', priorityLabel: 'Загальна черга', status: 'WAITING', statusLabel: 'Очікує', source: 'KIOSK', issuedAt: '2026-11-23T08:00:00Z', waitedMinutes: 3.5, slaBreached: false };
const CALLED = { ...WAITING, status: 'CALLED', statusLabel: 'Викликано', roomId: ROOM.id, roomName: 'Кабінет 3', callCount: 1 };
const DONE = { ...CALLED, status: 'DONE', statusLabel: 'Обслуговано' };
const DESK_RIGHTS = { QueueTicketsRead: 2, QueueTicketIssue: 2, QueueCallNext: 2, QueueTicketRecall: 2, QueueTicketStart: 2, QueueTicketDone: 2, QueueTicketNoShow: 2, QueueTicketReturn: 2, QueueTicketCancel: 2, QueueTicketLinkOrder: 2 };

async function anonymous (page, api) {
  await page.route('**/api/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    const key = `${req.method()} ${path}`;
    if (Object.prototype.hasOwnProperty.call(api, key)) {
      const v = api[key];
      return typeof v === 'function' ? v(route) : route.fulfill({ json: v });
    }
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
}

test('черга: робоче місце медсестри викликає наступного і завершує обслуговування', async ({ page }) => {
  let state = WAITING;
  await signedIn(page, { rights: { hasFullRights: false, operationRights: DESK_RIGHTS }, labRole: 'PHLEBOTOMIST', clinic: { modules: { queue: true } }, organization: { id: TENANT, name: 'Тестовий тенант' }, api: {} });
  const posts = [];
  await page.route('**/api/v1/lab/queue/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    if (req.method() === 'GET' && path === '/api/v1/lab/queue/tickets') return route.fulfill({ json: [state] });
    if (req.method() === 'POST') {
      posts.push({ path, body: req.postDataJSON() });
      if (path.endsWith('/call-next')) { state = CALLED; return route.fulfill({ json: CALLED }); }
      if (path.endsWith('/done')) { state = DONE; return route.fulfill({ json: DONE }); }
    }
    return route.fulfill({ status: 403, json: { title: 'Операція відхилена', status: 403, detail: 'немає права' } });
  });
  await page.addInitScript(id => window.localStorage.setItem('medlink.lis.queueRoom', id), ROOM.id);
  await page.goto('/laboratory/queue');
  await expect(page.getByTestId('queueTickets')).toContainText('А-001');
  await expect(page.getByTestId('queueTabSetup')).toHaveCount(0);
  await expect(page.getByTestId('queueTabReport')).toHaveCount(0);
  await expect(page.getByTestId('queueCallNext')).toBeEnabled();
  await page.getByTestId('queueCallNext').click();
  await expect(page.getByTestId('queueCurrent')).toContainText('А-001');
  await expect(page.getByTestId('queueCurrent')).toContainText('Кабінет 3');
  await page.getByTestId('queueCurrentDone').click();
  await expect(page.getByTestId('queueCurrent')).toHaveCount(0);
  expect(posts.map(p => p.path)).toEqual(['/api/v1/lab/queue/call-next', `/api/v1/lab/queue/tickets/${CALLED.id}/done`]);
  expect(posts[0].body).toEqual({ roomId: ROOM.id });
});

test('черга: адміністратор додає послугу, бачить звіт і відкриває табло свого тенанта', async ({ page, context }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { queue: true } }, organization: { id: TENANT, name: 'Тестовий тенант' }, api: {
    '/api/v1/lab/queue/services': [SERVICE], '/api/v1/lab/queue/rooms': [ROOM], '/api/v1/lab/queue/tickets': [],
    '/api/v1/lab/queue/report': { from: '2026-11-23', to: '2026-11-23', total: 3, byService: [{ key: 'А', label: 'Забір крові', slaMinutes: 15, issued: 3, served: 2, noShow: 1, waiting: 0, avgWaitMinutes: 6.5, p90WaitMinutes: 9, slaBreaches: 0 }], byPriority: [] }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/queue/services')) posts.push(r.postDataJSON()); });
  await page.goto('/laboratory/queue');
  await page.getByTestId('queueTabSetup').click();
  await page.getByTestId('queueServiceAdd').click();
  await page.getByTestId('queueServiceCode').fill('Б');
  await page.getByTestId('queueServiceName').fill('Здача матеріалу');
  await page.getByTestId('queueServiceSave').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toMatchObject({ code: 'Б', name: 'Здача матеріалу', kind: 'BLOOD', slaMinutes: 15, isActive: true });
  await page.getByTestId('queueTabReport').click();
  await page.getByTestId('queueReportRun').click();
  await expect(page.getByTestId('queueReport')).toContainText('Забір крові');
  await expect(page.getByTestId('queueReport')).toContainText('6.5');
  const [board] = await Promise.all([context.waitForEvent('page'), page.getByTestId('queueOpenBoard').click()]);
  expect(new URL(board.url()).pathname).toBe(`/queue/${TENANT}/board`);
});

test('черга: вимкнений модуль ховає пункт меню і сторінку', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { queue: false } }, organization: { id: TENANT, name: 'Тестовий тенант' } });
  await page.goto('/laboratory/queue');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('queueDesk')).toHaveCount(0);
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Реєстрація направлень');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Електронна черга');
});

test('черга: увімкнений модуль показує пункт меню', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { queue: true } }, organization: { id: TENANT, name: 'Тестовий тенант' } });
  await page.goto('/laboratory/dashboard');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Електронна черга');
});

test('черга: лаборант без прав черги бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ResultsRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: { queue: true } } });
  await page.goto('/laboratory/queue');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});

test('кіоск без входу: пацієнт бере талон з QR', async ({ page }) => {
  const takes = [];
  await anonymous(page, {
    [`GET /api/v1/lab/queue/public/${TENANT}/services`]: [{ id: SERVICE.id, code: 'А', name: 'Забір крові', kind: 'BLOOD' }],
    [`POST /api/v1/lab/queue/public/${TENANT}/tickets`]: route => { takes.push(route.request().postDataJSON()); return route.fulfill({ status: 201, json: { ...WAITING, ahead: 2, number: 'А-007', priority: 'BENEFIT', priorityLabel: 'Пільгова категорія', qrSvg: '<svg data-testid="qr"></svg>' } }); }
  });
  await page.goto(`/queue/${TENANT}/kiosk`);
  await page.getByTestId('queueKioskService-А').click();
  await page.getByText('Пільгова категорія').click();
  await page.getByTestId('queueKioskTake').click();
  await expect(page.getByTestId('queueKioskNumber')).toHaveText('А-007');
  await expect(page.getByTestId('queueKioskAhead')).toHaveText('2');
  await expect(page.getByTestId('qr')).toHaveCount(1);
  expect(takes).toEqual([{ service: 'А', priority: 'BENEFIT' }]);
});

test('табло без входу: номер і кабінет без імен; вимкнена черга показує повідомлення', async ({ page }) => {
  await anonymous(page, {
    [`GET /api/v1/lab/queue/public/${TENANT}/board`]: { day: '2026-11-23', version: '1-1-1', calls: [{ number: 'А-001', room: 'Кабінет 3', status: 'CALLED', calledAt: '2026-11-23T08:10:00Z', callCount: 1 }], waiting: [{ code: 'А', name: 'Забір крові', count: 4 }] }
  });
  await page.goto(`/queue/${TENANT}/board`);
  await expect(page.getByTestId('queueBoardCall')).toContainText('А-001');
  await expect(page.getByTestId('queueBoardCall')).toContainText('Кабінет 3');
  await expect(page.getByTestId('queueBoard')).toContainText('Забір крові');
  await page.goto('/queue/0a282000-0000-4000-8000-000000000099/board');
  await expect(page.getByTestId('queueBoardError')).toContainText('вимкнено');
});

test('мале табло кабінету і стан талона за QR', async ({ page }) => {
  await anonymous(page, {
    [`GET /api/v1/lab/queue/public/${TENANT}/rooms/${ROOM.id}`]: { id: ROOM.id, code: '3', name: 'Кабінет 3', current: { number: 'А-001', status: 'CALLED' }, version: '1-1' },
    'GET /api/v1/lab/queue/public/tickets/abc123': { ...CALLED, ahead: 0 }
  });
  await page.goto(`/queue/${TENANT}/room/${ROOM.id}`);
  await expect(page.getByTestId('queueRoomNumber')).toHaveText('А-001');
  await page.goto('/queue/ticket/abc123');
  await expect(page.getByTestId('queueTicketNumber')).toHaveText('А-001');
  await expect(page.getByTestId('queueTicketStatus')).toContainText('Кабінет 3');
});
