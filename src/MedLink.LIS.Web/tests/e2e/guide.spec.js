const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const SC_WS = '0a300000-0000-4000-8000-000000000001';
const SC_NURSE = '0a300000-0000-4000-8000-000000000002';
const SC_SECOND = '0a300000-0000-4000-8000-000000000003';
const FOLDER = '0a300000-0000-4000-8000-000000000101';
const SET = '0a300000-0000-4000-8000-000000000201';
const READER = { GuideRead: 2, GuideProgressSave: 2, GuideAnchorReport: 2 };

const anchor = (id, testid, caption) => ({ id, code: 'e2e.' + testid, caption, strategies: [{ type: 'testid', value: `[data-testid="${testid}"]`, weight: 100 }], fingerprint: {} });

const WS_PLAY = {
  id: SC_WS, caption: 'Робочий стіл: пошук пробірки', startRoute: '/laboratory/workstation', versionNo: 1, variables: [],
  steps: [
    { id: '0a300000-0000-4000-8000-000000000011', stepType: 'info', title: 'Пошук за штрихкодом', body: 'Введіть штрихкод пробірки', route: '/laboratory/workstation', anchor: anchor('0a300000-0000-4000-8000-000000000021', 'wsSearch', 'Пошук'), highlight: 'element', placement: 'auto', expect: 'next' },
    { id: '0a300000-0000-4000-8000-000000000012', stepType: 'info', title: 'Журнал досліджень', body: 'Тут видно всі дослідження', route: '/laboratory/workstation', anchor: anchor('0a300000-0000-4000-8000-000000000022', 'workstationPage', 'Сторінка'), highlight: 'none', placement: 'center', expect: 'next' }
  ]
};

const infoPlay = (id, caption) => ({
  id, caption, startRoute: '/laboratory/dashboard', versionNo: 1, variables: [],
  steps: [
    { id: id.replace(/.$/, 'a'), stepType: 'info', title: caption + ': крок 1', body: 'Перший крок', route: '/laboratory/dashboard', highlight: 'none', placement: 'center', expect: 'next' },
    { id: id.replace(/.$/, 'b'), stepType: 'info', title: caption + ': крок 2', body: 'Другий крок', route: '/laboratory/dashboard', highlight: 'none', placement: 'center', expect: 'next' }
  ]
});

const head = (s, folderId) => ({ id: s.id, folderId: folderId || null, caption: s.caption, description: '', startRoute: s.startRoute, tags: [], requiredRoles: [], publishedVersion: 1, stepCount: s.steps.length, sets: [], setCodes: [] });

async function guideApi (page, { catalog, plays, presentations = [], files = {}, onWrite }) {
  const calls = [];
  await page.route('**/api/v1/guide/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname.replace('/api/v1/guide', '');
    calls.push({ method: req.method(), path, body: req.postData() ? req.postDataJSON() : null, auth: req.headers().authorization || '' });
    if (req.method() === 'GET' && path === '/apps/lab/catalog') return route.fulfill({ json: catalog });
    if (req.method() === 'GET' && path === '/progress/me') return route.fulfill({ json: [] });
    if (req.method() === 'GET' && path === '/presentations') return route.fulfill({ json: presentations });
    if (req.method() === 'GET' && files[path]) return route.fulfill(files[path]);
    const play = path.match(/^\/scenarios\/([^/]+)\/play$/);
    if (req.method() === 'GET' && play && plays[play[1]]) return route.fulfill({ json: plays[play[1]] });
    if (req.method() === 'POST' && (path === '/progress' || path === '/anchor-reports')) return route.fulfill({ json: {} });
    if (onWrite) { const r = onWrite(req.method(), path, req.postData() ? req.postDataJSON() : null); if (r) return route.fulfill(r); }
    return route.fulfill({ status: 403, json: { title: 'Операція відхилена', status: 403, detail: 'немає права' } });
  });
  return calls;
}

async function openHelp (page) {
  await page.getByTestId('guideHelpButton').click();
  await expect(page.getByTestId('guideDrawer')).toBeVisible();
}

test('інструкції: запуск з дашборду відкриває робочий стіл з підсвіченим першим кроком', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ...READER, ResultsRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  const calls = await guideApi(page, { catalog: { app: { code: 'lab' }, sets: [], folders: [{ id: FOLDER, caption: 'Аналітика', sortOrder: 0, sets: [], setCodes: [] }], scenarios: [head(WS_PLAY, FOLDER)] }, plays: { [SC_WS]: WS_PLAY } });
  await page.goto('/laboratory/dashboard');
  await openHelp(page);
  await page.getByTestId('guideDrawer').getByText('Аналітика').click();
  await page.getByTestId('guideDrawer').getByText('Робочий стіл: пошук пробірки').click();
  await expect(page).toHaveURL(/\/laboratory\/workstation/);
  const tip = page.locator('#medlink-guide-host .tip');
  await expect(tip).toContainText('Пошук за штрихкодом');
  await expect(tip).toContainText('1 / 2');
  await expect(page.locator('#medlink-guide-host .hole')).toBeVisible();
  const hole = await page.locator('#medlink-guide-host .hole').boundingBox();
  const field = await page.getByTestId('wsSearch').boundingBox();
  expect(hole.x).toBeLessThanOrEqual(field.x);
  expect(hole.x + hole.width).toBeGreaterThanOrEqual(field.x + field.width);
  await tip.getByText('Далі →').click();
  await expect(tip).toContainText('Журнал досліджень');
  await tip.getByText('Завершити').click();
  await expect(tip).toContainText('Готово!');
  const progress = calls.filter(c => c.path === '/progress').map(c => c.body.status);
  expect(progress).toEqual(['started', 'completed']);
  expect(calls.every(c => c.auth === 'Bearer e2e')).toBe(true);
  expect(calls.some(c => c.path === '/apps/lab/tree')).toBe(false);
});

test('інструкції: опублікована адміністратором інструкція — інший користувач знаходить і проходить її', async ({ page, context }) => {
  const nursePlay = infoPlay(SC_NURSE, 'Забір крові');
  let published = false;
  const writes = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ...READER, GuideEditorRead: 2, GuideAppSave: 2, GuideScenarioCreate: 2, GuideStepsReplace: 2, GuideVariablesReplace: 2, GuideScenarioPublish: 2 } }, labRole: 'LAB_ADMIN', clinic: { modules: {} } });
  await guideApi(page, {
    catalog: { app: { code: 'lab' }, sets: [], folders: [], scenarios: [] },
    plays: {},
    onWrite: (method, path, body) => {
      writes.push(method + ' ' + path);
      if (method === 'POST' && path === '/apps') return { json: { code: 'lab' } };
      if (method === 'GET' && path === '/apps/lab/tree') return { json: { folders: [], scenarios: published ? [head(nursePlay)] : [] } };
      if (method === 'POST' && path === '/scenarios') return { status: 201, json: { id: SC_NURSE, caption: body.caption, status: 'draft', steps: [], variables: [] } };
      if (method === 'PUT' && path === `/scenarios/${SC_NURSE}/steps`) return { json: { id: SC_NURSE } };
      if (method === 'PUT' && path === `/scenarios/${SC_NURSE}/variables`) return { json: { id: SC_NURSE } };
      if (method === 'GET' && path === `/scenarios/${SC_NURSE}`) return { json: { id: SC_NURSE, caption: 'Забір крові', status: published ? 'published' : 'draft', publishedVersion: published ? 1 : null, steps: nursePlay.steps, variables: [] } };
      if (method === 'POST' && path === `/scenarios/${SC_NURSE}/publish`) { published = true; return { json: { id: SC_NURSE, status: 'published', publishedVersion: 1 } }; }
      return null;
    }
  });
  await page.goto('/laboratory/dashboard');
  await openHelp(page);
  await page.getByTestId('guideDrawer').getByText('＋ Конструктор').click();
  const builder = page.locator('#medlink-guide-host .bld');
  await expect(builder).toContainText('Конструктор інструкцій');
  await builder.locator('input.inp').first().fill('Забір крові');
  await builder.getByText('＋ Крок без елемента').click();
  await builder.locator('[data-k=title]').fill('Забір крові: крок 1');
  await builder.getByText('Опублікувати').click();
  await expect.poll(() => writes.includes(`POST /scenarios/${SC_NURSE}/publish`)).toBe(true);
  expect(writes.indexOf('POST /scenarios')).toBeLessThan(writes.indexOf(`PUT /scenarios/${SC_NURSE}/steps`));

  const nurse = await context.newPage();
  await signedIn(nurse, { rights: { hasFullRights: false, operationRights: READER }, labRole: 'PHLEBOTOMIST', clinic: { modules: {} } });
  const calls = await guideApi(nurse, { catalog: { app: { code: 'lab' }, sets: [], folders: [], scenarios: published ? [head(nursePlay)] : [] }, plays: { [SC_NURSE]: nursePlay } });
  await nurse.goto('/laboratory/dashboard');
  await openHelp(nurse);
  await expect(nurse.getByTestId('guideDrawer')).not.toContainText('Конструктор');
  await expect(nurse.getByTestId('guideDrawer')).toContainText('Для цієї сторінки');
  await nurse.getByTestId('guideDrawer').getByText('Забір крові').first().click();
  const tip = nurse.locator('#medlink-guide-host .tip');
  await expect(tip).toContainText('Забір крові: крок 1');
  await tip.getByText('Далі →').click();
  await expect(tip).toContainText('Забір крові: крок 2');
  await tip.getByText('Завершити').click();
  await expect(tip).toContainText('Інструкцію «Забір крові» пройдено.');
  expect(calls.filter(c => c.path === '/progress').map(c => c.body.status)).toEqual(['started', 'completed']);
  expect(calls.some(c => c.path === '/apps/lab/tree' || c.path === '/apps')).toBe(false);
});

test('інструкції: режим презентації показує інструкції набору й кроки по черзі та відеоогляд', async ({ page }) => {
  const first = infoPlay(SC_NURSE, 'Перша');
  const second = infoPlay(SC_SECOND, 'Друга');
  await signedIn(page, { rights: { hasFullRights: false, operationRights: READER }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  const set = { id: SET, code: 'start', caption: 'Перший день', description: 'Огляд', color: '#e65100', estMinutes: 4, scenarioCount: 2, totalCount: 2, unavailableCount: 0, scenarios: [{ id: SC_NURSE, caption: 'Перша', estMinutes: 2 }, { id: SC_SECOND, caption: 'Друга', estMinutes: 2 }] };
  const calls = await guideApi(page, {
    catalog: { app: { code: 'lab' }, sets: [set], folders: [], scenarios: [head(first), head(second)] },
    plays: { [SC_NURSE]: first, [SC_SECOND]: second },
    presentations: [{ code: 'overview', title: 'Загальний огляд системи', description: 'Усі блоки', durationSec: 311, sortOrder: 1, available: true, videoUrl: '/api/v1/guide/presentations/overview/video', posterUrl: null, subtitlesUrl: '/api/v1/guide/presentations/overview/subtitles' }],
    files: {
      '/presentations/overview/video': { status: 200, contentType: 'video/mp4', body: Buffer.alloc(64) },
      '/presentations/overview/subtitles': { status: 200, contentType: 'text/vtt', body: 'WEBVTT\n\n1\n00:00:00.000 --> 00:00:01.000\nОгляд\n' }
    }
  });
  await page.goto('/laboratory/dashboard');
  await openHelp(page);
  const drawer = page.getByTestId('guideDrawer');
  await expect(drawer).toContainText('Перший день');
  await expect(drawer).toContainText('2 інструкції · 4 хв · пройдено 0 з 2');
  await drawer.getByText('▶ Показати все').click();
  const tip = page.locator('#medlink-guide-host .tip');
  await expect(tip).toContainText('Перша: крок 1');
  await expect(tip).toContainText('Набір «Перший день» · 1 з 2');
  await tip.getByText('Далі →').click();
  await expect(tip).toContainText('Перша: крок 2');
  await tip.getByText('Завершити').click();
  await expect(tip).toContainText('Далі: Друга');
  await tip.getByText('Почати').click();
  await expect(tip).toContainText('Друга: крок 1');
  await expect(tip).toContainText('Набір «Перший день» · 2 з 2');
  await tip.getByText('Далі →').click();
  await tip.getByText('Завершити').click();
  await expect(tip).toContainText('Набір пройдено');
  await tip.getByText('Закрити').click();

  await openHelp(page);
  await expect(drawer).toContainText('Відеоогляди системи');
  await drawer.getByText('Відеоогляди системи').click();
  const pres = page.locator('#medlink-guide-host .pres');
  await expect(pres).toContainText('Загальний огляд системи');
  await pres.locator('.pcard').click();
  await expect(pres.locator('video')).toHaveAttribute('src', /^blob:/);
  expect(calls.filter(c => c.path === '/presentations/overview/video').every(c => c.auth === 'Bearer e2e')).toBe(true);
});

test('інструкції: без права перегляду кнопки допомоги немає', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { ResultsRead: 2 } }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} } });
  const calls = await guideApi(page, { catalog: { sets: [], folders: [], scenarios: [] }, plays: {} });
  await page.goto('/laboratory/dashboard');
  await expect(page.getByTestId('headerUser')).toBeVisible();
  await page.waitForTimeout(3500);
  await expect(page.getByTestId('guideHelpButton')).toHaveCount(0);
  expect(calls.length).toBe(0);
});
