const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const KEY_ID = '0a283000-0000-4000-8000-000000000101';
const PATIENT = '0a283000-0000-4000-8000-000000000201';
const ORDER_ID = '0a283000-0000-4000-8000-000000000301';
const ACTIVE = { id: KEY_ID, kind: 'DOCTOR', kindLabel: 'Лікар-замовник', subjectId: 'd1', subjectName: 'Лікаренко Петро', issuedTo: 'Лікар', keyHint: 'AbCd', createdOn: '2026-11-23T08:00:00Z', expiresAt: '2027-11-23T00:00:00Z', revokedAt: null, lastUsedAt: null, state: 'ACTIVE' };
const PORTAL_ORDER = { id: ORDER_ID, orderNumber: '2611-283001', orderDatetime: '2026-11-23T08:00:00Z', status: 'RELEASED', portalStatus: 'RELEASED', patientName: 'Порталенко Ольга', clinicNumber: 'P-1', hasCritical: false, isUrgentCito: false };

test('доступ до порталів: адміністратор видає ключ (показується один раз) і відкликає', async ({ page }) => {
  const posts = [];
  let keys = [ACTIVE];
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { doctorPortal: true } }, api: {
    '/api/v1/lab/context/employees': [{ id: 'd1', fullName: 'Лікаренко Петро' }], '/api/v1/lab/clients': []
  } });
  await page.route('**/api/v1/lab/partner-keys**', route => {
    const req = route.request();
    if (req.method() === 'GET') return route.fulfill({ json: keys });
    posts.push({ path: new URL(req.url()).pathname, body: req.postDataJSON() });
    if (req.url().endsWith('/revoke')) { keys = [{ ...ACTIVE, state: 'REVOKED', revokedAt: '2026-11-23T09:00:00Z' }]; return route.fulfill({ json: { id: KEY_ID, revokedAt: '2026-11-23T09:00:00Z' } }); }
    return route.fulfill({ status: 201, json: { id: 'new', kind: 'DOCTOR', subjectName: 'Лікаренко Петро', expiresAt: '2027-11-23T00:00:00Z', keyHint: 'WxYz', key: 'mlp_secret_once_WxYz', portalPath: '/partner' } });
  });
  await page.goto('/laboratory/partner-access');
  await expect(page.getByTestId('partnerKeys')).toContainText('Лікаренко Петро');
  await expect(page.getByTestId('partnerKeys')).toContainText('…AbCd');
  await expect(page.getByTestId('partnerPortalUrl')).toContainText('/partner');
  await page.getByTestId('partnerIssueOpen').click();
  await page.getByTestId('partnerSubject').first().click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Лікаренко Петро' }).first().click();
  await page.getByTestId('partnerIssueSave').click();
  await expect(page.getByTestId('partnerNewKey')).toHaveValue('mlp_secret_once_WxYz');
  expect(posts[0]).toEqual({ path: '/api/v1/lab/partner-keys', body: { kind: 'DOCTOR', subjectId: 'd1', issuedTo: '', days: 365 } });
  await page.keyboard.press('Escape');
  await page.getByTestId(`partnerRevoke-${KEY_ID}`).click();
  await page.getByRole('button', { name: 'Відкликати' }).last().click();
  await expect.poll(() => posts.length).toBe(2);
  expect(posts[1].path).toBe(`/api/v1/lab/partner-keys/${KEY_ID}/revoke`);
  await expect(page.getByTestId('partnerKeys')).toContainText('Відкликано');
});

test('доступ до порталів: без права або з вимкненими порталами сторінка закрита', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: { doctorPortal: true } } });
  await page.goto('/laboratory/partner-access');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Доступ до порталів');
});

test('доступ до порталів: адміністратор із вимкненими порталами не бачить сторінки', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { doctorPortal: false, clinicPortal: false } } });
  await page.goto('/laboratory/partner-access');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Доступ до порталів');
});

test('портал клініки: вхід за ключем, замовлення, нове замовлення; невідомий ключ — помилка', async ({ page }) => {
  const headers = [];
  const created = [];
  await page.route('**/api/v1/lab/partner/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    const key = req.headers()['x-medlink-partner-key'];
    headers.push(key);
    if (key !== 'mlp_good') return route.fulfill({ status: 401, json: { title: 'Ключ недійсний', status: 401, detail: 'Ключ доступу недійсний, відкликаний або його строк дії минув.', code: 'PARTNER_KEY_INVALID' } });
    if (path.endsWith('/partner/me')) return route.fulfill({ json: { kind: 'CLINIC', kindLabel: 'Клініка-клієнт', subjectName: 'Клініка Здоров\'я', canCreateOrders: true, canPrintLabels: true, canSeeInvoices: true } });
    if (path.endsWith('/partner/orders') && req.method() === 'GET') return route.fulfill({ json: [PORTAL_ORDER] });
    if (path.endsWith('/partner/orders') && req.method() === 'POST') { created.push(req.postDataJSON()); return route.fulfill({ status: 201, json: { id: ORDER_ID, orderNumber: '2611-283002', status: 'NEW' } }); }
    if (path.endsWith('/partner/catalog')) return route.fulfill({ json: { profiles: [], tests: [{ code: 'GLU', name: 'Глюкоза' }] } });
    if (path.endsWith(`/partner/orders/${ORDER_ID}`)) return route.fulfill({ json: { ...PORTAL_ORDER, tests: [], pendingTests: [] } });
    return route.fulfill({ json: [] });
  });
  await page.goto('/partner');
  await page.getByTestId('partnerKey').fill('mlp_wrong');
  await page.getByTestId('partnerLogin').click();
  await expect(page.getByTestId('partnerPortal')).toContainText('недійсний');
  await page.getByTestId('partnerKey').fill('mlp_good');
  await page.getByTestId('partnerLogin').click();
  await expect(page.getByTestId('partnerPortal')).toContainText('Клініка-клієнт: Клініка Здоров\'я');
  await expect(page.getByTestId('partnerOrders')).toContainText('2611-283001');
  await page.getByTestId('partnerTabNew').click();
  await page.getByTestId('partnerLastName').fill('Порталенко');
  await page.getByTestId('partnerFirstName').fill('Ольга');
  await page.getByTestId('partnerBirthDate').fill('1991-02-03');
  await page.getByTestId('partnerCodes').first().click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Глюкоза (GLU)' }).first().click();
  await page.keyboard.press('Escape');
  await page.getByTestId('partnerCreate').click();
  await expect.poll(() => created.length).toBe(1);
  expect(created[0]).toMatchObject({ lastName: 'Порталенко', firstName: 'Ольга', birthDate: '1991-02-03', codes: ['GLU'] });
  expect(headers.filter(h => h === 'mlp_good').length).toBeGreaterThan(2);
});

test('кабінет пацієнта: посилання з кодом відкриває кабінет без входу і передає код у заголовку', async ({ page }) => {
  const seen = [];
  await page.route('**/api/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    if (path === `/api/v1/lab/portal/${PATIENT}/orders`) { seen.push(req.headers()['x-medlink-portal-access']); return route.fulfill({ json: [{ id: ORDER_ID, orderNumber: '2611-283001', orderDatetime: '2026-11-23T08:00:00Z', status: 'RELEASED', progress: { totalTests: 1, releasedTests: 1, pendingTests: 0, percent: 100 }, profiles: [] }] }); }
    return route.fulfill({ status: 401, json: { title: 'Не авторизовано', status: 401 } });
  });
  await page.goto(`/portal/${PATIENT}/orders?access=abc.SIGNED`);
  await expect(page.getByTestId('portalOrders')).toContainText('2611-283001');
  await expect(page.getByTestId('authInProgress')).toHaveCount(0);
  expect(seen[0]).toBe('abc.SIGNED');
  expect(new URL(page.url()).search).toBe('');
});

test('картка замовлення: працівник із правом копіює посилання на кабінет пацієнта', async ({ page, context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2, ResultsRead: 2, PortalLinkIssue: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: {
    [`/api/v1/lab/orders/${ORDER_ID}`]: { id: ORDER_ID, orderNumber: '2611-283001', status: 'RELEASED', patientId: PATIENT, orderDatetime: '2026-11-23T08:00:00Z', allowedActions: [], patient: { id: PATIENT, fullName: 'Порталенко Ольга', gender: 'F' }, tests: [], samples: [] },
    [`/api/v1/lab/orders/${ORDER_ID}/transitions`]: [],
    [`/api/v1/lab/portal-links/${PATIENT}`]: { patientId: PATIENT, access: 'abc.SIGNED', expiresAt: '2027-02-21T00:00:00Z', path: `/portal/${PATIENT}/orders?access=abc.SIGNED`, url: `https://lab.example.org/portal/${PATIENT}/orders?access=abc.SIGNED` }
  } });
  await page.goto(`/laboratory/orders/${ORDER_ID}`);
  await page.locator('button:has-text("more_horiz")').click();
  await page.getByTestId('orderPortalLink').click();
  await expect(page.locator('.q-notification')).toContainText('Посилання на кабінет скопійовано');
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(`https://lab.example.org/portal/${PATIENT}/orders?access=abc.SIGNED`);
});
