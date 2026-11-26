const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a260000-0000-4000-8000-000000000401';
const TASK_ID = '0a260000-0000-4000-8000-000000000501';
const ORDER_A = '0a260000-0000-4000-8000-000000000402';
const ORDER_B = '0a260000-0000-4000-8000-000000000403';

const SUBMISSIONS = {
  mode: 'MOCK',
  summary: { FAILED: 1 },
  notSent: [{ id: ORDER_A, orderNumber: '2611-000402', patientName: 'Пацієнтка Друга', releasedAt: '2026-11-23T08:00:00Z' }],
  items: [{ id: TASK_ID, orderId: ORDER_ID, orderNumber: '2611-000401', patientName: 'Пацієнтка Перша', referralNumber: 'E-26-1', kind: 'SUBMIT_DR', kindLabel: 'Відправка звіту', status: 'FAILED', statusLabel: 'Потрібна дія', attempts: 1, lastError: 'ЕСОЗ відхилила пакет: Issued date must be in the past', canRetry: true, canCancel: true }]
};

const queueItem = (orderId, orderNumber, patientName) => ({ orderId, orderNumber, patientName, releasedAt: '2026-11-23T08:00:00Z', waitingDays: 0, ehealthLabel: 'ЕСОЗ: не надіслано', ready: true, problems: [] });
const QUEUE = { total: 1, ready: 1, batchLimit: 100, serverSideSigning: true, signer: 'MOCK', simulated: true, items: [queueItem(ORDER_A, '2611-000402', 'Пацієнтка Друга')] };
const QUEUE_LIVE = { total: 2, ready: 2, batchLimit: 100, serverSideSigning: false, signer: 'KEP', simulated: false, items: [queueItem(ORDER_A, '2611-000402', 'Пацієнтка Друга'), queueItem(ORDER_B, '2611-000403', 'Пацієнт Третій')] };

const PACKAGE = id => ({ diagnostic_report: { id: `dr-${id.slice(-3)}`, status: 'final', conclusion: 'Гемоглобін у межах норми' }, observations: [{ value_quantity: { value: 4.5, unit: 'г/л' } }] });
const prepared = id => ({ results: [{ orderId: id, ok: true, error: null, prepared: { orderId: id, submission: { package: PACKAGE(id) } } }], ok: 1, failed: 0 });
const BATCH_RIGHTS = { EhealthSubmissionsRead: 2, EhealthRead: 2, EhealthReportSubmit: 2, EhealthSignQueuePrepare: 2, EhealthSignQueueSubmit: 2 };

const IIT_STAND_IN = `
window.__signed = [];
window.__iitSettings = null;
window.EndUserConstants = { EndUserLibraryType: { JS: 0, SW: 1 }, EU_SIGN_TYPE_PARAMETER: 'SignType', EU_SIGN_TYPE_CADES_X_LONG: 4 };
window.EndUserKeyMedia = function (km) { Object.assign(this, km); };
window.EndUser = function (_, type) { this.type = type; };
window.EndUser.prototype.IsInitialized = function () { return Promise.resolve(false); };
window.EndUser.prototype.Initialize = function (settings) { window.__iitSettings = settings; return Promise.resolve(); };
window.EndUser.prototype.SetRuntimeParameter = function () {};
window.EndUser.prototype.ResetPrivateKey = function () { return Promise.resolve(); };
window.EndUser.prototype.ReadPrivateKeyBinary = function (data, password) {
  if (password !== 'secret') return Promise.reject(new Error('Невірний пароль'));
  return Promise.resolve({ subjCN: 'Тестовий Лікар', subjDRFOCode: '1234567890', serial: 'SER-1', issuerCN: 'Тестовий ЦСК' });
};
window.EndUser.prototype.SignDataInternal = function (attached, bytes) {
  window.__signed.push(new TextDecoder().decode(bytes));
  return Promise.resolve('U0lHTkVE' + window.__signed.length);
};
window.EndUser.prototype.GetLibraryInfo = function () {
  return Promise.resolve({ supported: true, loaded: false, isNativeLibraryNeedUpdate: false, isWebExtensionSupported: true, isWebExtensionInstalled: false, nativeLibraryInstallURL: 'https://iit.example/install', webExtensionInstallURL: 'https://iit.example/extension' });
};
`;

const WIDGET_STAND_IN = `
window.__frames = [];
window.FrameEndUser = function (parentId, id, uri, formType) { window.__frames.push({ parentId, id, uri, formType }); };
window.FrameEndUser.FormType = { ReadPKey: 1 };
window.FrameEndUser.SignAlgo = { DSTU4145WithGOST34311: 1 };
window.FrameEndUser.SignType = { CAdES_X_Long: 4 };
window.FrameEndUser.prototype.ReadPrivateKey = function () { return new Promise(function () {}); };
window.FrameEndUser.prototype.ResetPrivateKey = function () {};
window.FrameEndUser.prototype.destroy = function () {};
`;

async function iitStandIn (page) {
  await page.route('**/statics/js/euscp.js', route => route.fulfill({ contentType: 'application/javascript', body: IIT_STAND_IN }));
  await page.route('**/statics/js/eusign.js', route => route.fulfill({ contentType: 'application/javascript', body: WIDGET_STAND_IN }));
}

function capturePosts (page) {
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/api/v1/lab/ehealth/')) posts.push({ url: new URL(r.url()).pathname, body: r.postData() ? r.postDataJSON() : null }); });
  return posts;
}

test('відправка в ЄСОЗ: задачу з помилкою повторюють з екрана, пачку в тестовому режимі підписує тестовий підписувач', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/ehealth/submissions': SUBMISSIONS, '/api/v1/lab/ehealth/sign-queue': QUEUE,
    [`/api/v1/lab/ehealth/outbox/${TASK_ID}/retry`]: { id: TASK_ID, status: 'NEW' },
    '/api/v1/lab/ehealth/sign-queue/prepare': prepared(ORDER_A),
    [`/api/v1/lab/orders/${ORDER_A}/ehealth/mock-sign`]: { signedData: 'TU9DSw==', signer: { drfo: '1111111111', name: 'Тестовий сертифікат', certSerial: 'MOCK-1' }, mock: true },
    '/api/v1/lab/ehealth/sign-queue/submit': { results: [{ orderId: ORDER_A, ok: true, error: null }], ok: 1, failed: 0 }
  } });
  const posts = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/api/v1/lab/')) posts.push({ url: new URL(r.url()).pathname, body: r.postData() ? r.postDataJSON() : null }); });
  await page.goto('/laboratory/ehealth');
  await expect(page.getByTestId(`ehealthStatus-${TASK_ID}`)).toContainText('Потрібна дія');
  await expect(page.getByTestId(`ehealthError-${TASK_ID}`)).toContainText('Issued date must be in the past');
  await page.getByTestId(`ehealthRetry-${TASK_ID}`).click();
  await expect(page.locator('.q-notification')).toContainText('Задачу повернуто в чергу');
  await expect(page.getByTestId('ehealthSignBatch')).toBeDisabled();
  await page.getByTestId('ehealthQueueTable').locator('tbody .q-checkbox').first().click();
  await page.getByTestId('ehealthSignBatch').click();
  await expect(page.getByTestId('batchSigningKeyDialog')).toHaveCount(0);
  await expect(page.getByTestId('ehealthBatchSignChangeKey')).toHaveCount(0);
  await page.getByTestId('ehealthBatchSignStart').click();
  await expect(page.getByTestId(`ehealthBatchSignStatus-${ORDER_A}`)).toContainText('Поставлено в чергу відправки');
  await expect(page.getByTestId('ehealthBatchSignProgress')).toContainText('Оброблено діагностичних звітів (1/1)');
  expect(posts.map(p => p.url)).toEqual([`/api/v1/lab/ehealth/outbox/${TASK_ID}/retry`, '/api/v1/lab/ehealth/sign-queue/prepare', `/api/v1/lab/orders/${ORDER_A}/ehealth/mock-sign`, '/api/v1/lab/ehealth/sign-queue/submit']);
  expect(posts[1].body).toEqual({ orderIds: [ORDER_A] });
  expect(posts[2].body).toEqual({ kind: 'submit' });
  expect(posts[3].body).toEqual({ items: [{ orderId: ORDER_A, signedData: 'TU9DSw==', signer: { drfo: '1111111111', name: 'Тестовий сертифікат', certSerial: 'MOCK-1' } }] });
  await page.getByTestId('ehealthBatchSignClose').click();
  await expect(page.getByTestId('ehealthBatchSignDialog')).toHaveCount(0);
});

test('відправка в ЄСОЗ: пачку підписують у браузері власним ключем, рядок з помилкою показує її', async ({ page }) => {
  await iitStandIn(page);
  await signedIn(page, { rights: { hasFullRights: false, operationRights: BATCH_RIGHTS }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {
    '/api/v1/lab/ehealth/submissions': { ...SUBMISSIONS, mode: 'LIVE' }, '/api/v1/lab/ehealth/sign-queue': QUEUE_LIVE
  } });
  await page.route('**/api/v1/lab/ehealth/sign-queue/prepare', route => route.fulfill({ json: prepared(route.request().postDataJSON().orderIds[0]) }));
  await page.route('**/api/v1/lab/ehealth/sign-queue/submit', route => {
    const item = route.request().postDataJSON().items[0];
    const ok = item.orderId === ORDER_A;
    return route.fulfill({ json: { results: [{ orderId: item.orderId, ok, error: ok ? null : 'Підписаний вміст не збігається з підготовленим пакетом' }], ok: ok ? 1 : 0, failed: ok ? 0 : 1 } });
  });
  const posts = capturePosts(page);
  await page.goto('/laboratory/ehealth');
  await page.getByTestId('ehealthQueueTable').locator('tbody .q-checkbox').nth(0).click();
  await page.getByTestId('ehealthQueueTable').locator('tbody .q-checkbox').nth(1).click();
  await page.getByTestId('ehealthSignBatch').click();

  const keyDialog = page.getByTestId('batchSigningKeyDialog');
  await expect(keyDialog).toContainText('Ідентифікація за цифровим підписом');
  await expect(page.getByTestId('batchSigningTab-file')).toContainText('Файловий носій');
  await expect(page.getByTestId('batchSigningTab-flashDrive')).toContainText('Апаратний ключ');
  await expect(page.getByTestId('batchSigningTab-vidget')).toContainText('Віджет IIT');
  await page.getByTestId('batchSigningTab-flashDrive').click();
  await expect(page.getByTestId('batchSigningKeyError')).toContainText('потребує встановлення web-розширення');
  await expect(page.getByTestId('batchSigningKeyError').locator('a').first()).toHaveAttribute('href', 'https://iit.example/extension');
  await page.getByTestId('batchSigningTab-vidget').click();
  await expect(page.getByTestId('batchSigningWithWidget')).toBeVisible();
  expect(await page.evaluate(() => window.__frames.map(f => f.uri))).toEqual(['https://eu.iit.com.ua/sign-widget/v20240301_new/']);
  await page.getByTestId('batchSigningTab-file').click();

  await page.locator('#batchAddKeyFile').setInputFiles({ name: 'Key-6.dat', mimeType: 'application/octet-stream', buffer: Buffer.from('key') });
  await page.getByTestId('batchSigningPassword').fill('secret');
  await page.getByTestId('batchSigningReadKey').click();
  await expect(page.getByTestId('signingCertificate')).toContainText('Тестовий Лікар');
  expect(await page.evaluate(() => window.__iitSettings.httpProxyServiceURL)).toBe('/api/v1/lab/digital-signature');
  await page.getByTestId('batchSigningContinue').click();

  await page.getByTestId('ehealthBatchSignStart').click();
  await expect(page.getByTestId(`ehealthBatchSignStatus-${ORDER_A}`)).toContainText('Поставлено в чергу відправки');
  await expect(page.getByTestId(`ehealthBatchSignStatus-${ORDER_B}`)).toContainText('Помилка');
  await expect(page.getByTestId('ehealthBatchSignProgress')).toContainText('Оброблено діагностичних звітів (2/2)');
  await page.getByTestId(`ehealthBatchSignStatus-${ORDER_B}`).locator('button').click();
  await expect(page.getByTestId(`ehealthBatchSignError-${ORDER_B}`)).toContainText('Підписаний вміст не збігається з підготовленим пакетом');

  expect(await page.evaluate(() => window.__signed)).toEqual([JSON.stringify(PACKAGE(ORDER_A)), JSON.stringify(PACKAGE(ORDER_B))]);
  expect(posts.map(p => p.url)).toEqual(['/api/v1/lab/ehealth/sign-queue/prepare', '/api/v1/lab/ehealth/sign-queue/submit', '/api/v1/lab/ehealth/sign-queue/prepare', '/api/v1/lab/ehealth/sign-queue/submit']);
  expect(posts[1].body).toEqual({ items: [{ orderId: ORDER_A, signedData: 'U0lHTkVE1', signer: { drfo: '1234567890', name: 'Тестовий Лікар', certSerial: 'SER-1' } }] });
  expect(posts.some(p => p.url.includes('mock-sign') || p.url.endsWith('/sign-queue/sign'))).toBe(false);
});

test('кнопку пачкового підпису не бачить роль без права підготовки й постановки пачки в чергу', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { EhealthSubmissionsRead: 2, EhealthRead: 2, EhealthReportSubmit: 2, EhealthSignQueuePrepare: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: {
    '/api/v1/lab/ehealth/submissions': SUBMISSIONS, '/api/v1/lab/ehealth/sign-queue': QUEUE
  } });
  await page.goto('/laboratory/ehealth');
  await expect(page.getByTestId('ehealthQueueTable')).toContainText('2611-000402');
  await expect(page.getByTestId('ehealthSignBatch')).toHaveCount(0);
});

test('профіль без права перегляду відправок бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  await page.goto('/laboratory/ehealth');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
});
