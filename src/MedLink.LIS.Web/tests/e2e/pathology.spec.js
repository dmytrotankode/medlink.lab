const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const INTAKE_RIGHTS = { PathologyRead: 2, PathologyIntakeAccept: 2, PathologyIntakeReject: 2 };

const OBJ1 = { id: '0a291000-0000-4000-8000-000000000011', letter: 'A', mark: '1', description: 'Тканина молочної залози', fixative: '10% нейтральний формалін', fixationHours: 96.5, fixationWarning: 'Фіксація 96,5 год — більше за максимум 72 год: ІГХ може бути ненадійним', barcode: 'PO00000011', labeled: true, problem: null, isExternal: false };
const OBJ2 = { id: '0a291000-0000-4000-8000-000000000012', letter: 'B', mark: '2', description: 'Лімфатичний вузол', fixative: '10% нейтральний формалін', fixationHours: 12, fixationWarning: null, barcode: 'PO00000012', labeled: true, problem: null, isExternal: false };
const REFERRAL = {
  id: '0a291000-0000-4000-8000-000000000001', orderNumber: '2611-000101', createdAt: '2026-11-23T08:00:00Z', patient: 'Гістологічна Олена', birthday: '1971-05-14', source: 'INPATIENT', sourceLabel: 'Стаціонар',
  kind: 'BIOPSY', kindLabel: 'Біопсія діагностична', cito: false, department: 'Онкохірургія', doctor: 'Ткаченко В. Ю.', containers: 2, unlabeled: 0, priorCases: [],
  referral: { form014: { facility: 'КНП «Обласний онкологічний центр»' }, biopsyKindLabel: 'первинна', referringDoctor: 'Ткаченко В. Ю.', markingText: '2 контейнери', clinicalData: 'Пухлина 2 см', clinicalDiagnosis: 'C50.4' },
  objects: [OBJ1, OBJ2]
};
const UNLABELLED = { ...REFERRAL, id: '0a291000-0000-4000-8000-000000000002', orderNumber: '2611-000102', patient: 'Без Маркування', unlabeled: 1, objects: [OBJ2, { ...OBJ1, labeled: false, mark: '?', problem: 'Маркування на контейнері відсутнє', fixationWarning: null }] };

async function intake (page, rights, list, posts) {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: {} });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    if (req.method() === 'GET' && path === '/api/v1/lab/pathology/incoming') return route.fulfill({ json: list });
    if (req.method() === 'POST') {
      posts.push({ path, body: req.postDataJSON() });
      return route.fulfill({ json: { id: REFERRAL.id, caseNo: 'ПГД-26-0001', intakeStatus: 'ACCEPTED', slaDueAt: '2026-11-30T08:00:00Z' } });
    }
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
}

test('прийом ПГД: направлення з двома контейнерами, попередження про фіксацію, прийом після сканування обох', async ({ page }) => {
  const posts = [];
  await intake(page, INTAKE_RIGHTS, [REFERRAL], posts);
  await page.goto('/laboratory/pathology/intake');
  const panel = page.getByTestId('intakePanel');
  await expect(panel).toContainText('Контейнери (0 з 2 відскановано)');
  await expect(panel).toContainText('КНП «Обласний онкологічний центр»');
  await expect(panel.getByTestId('fixationWarning')).toContainText('більше за максимум 72 год');
  await expect(page.getByTestId('acceptBtn')).toBeDisabled();
  await page.getByTestId('scan-1').click();
  await page.getByTestId('containerScan').fill('PO00000012');
  await page.getByTestId('containerScan').press('Enter');
  await expect(panel).toContainText('Контейнери (2 з 2 відскановано)');
  await expect(page.getByTestId('acceptBtn')).toBeEnabled();
  await page.getByTestId('acceptBtn').click();
  await expect(page.locator('body')).toContainText('Прийнято: справа ПГД-26-0001');
  expect(posts).toEqual([{ path: `/api/v1/lab/pathology/incoming/${REFERRAL.id}/accept`, body: { scannedBarcodes: ['PO00000011', 'PO00000012'] } }]);
});

test('прийом ПГД: контейнер без маркування блокує прийом, відмова лишається доступною', async ({ page }) => {
  const posts = [];
  await intake(page, INTAKE_RIGHTS, [UNLABELLED], posts);
  await page.goto('/laboratory/pathology/intake');
  const panel = page.getByTestId('intakePanel');
  await expect(panel).toContainText('Маркування на контейнері відсутнє');
  await expect(panel).toContainText('Контейнери без маркування — прийом заблоковано');
  await page.getByTestId('scan-2').click();
  await expect(page.getByTestId('acceptBtn')).toBeDisabled();
  await expect(page.getByTestId('rejectBtn')).toBeEnabled();
});

test('прийом ПГД: лише перегляд без права на прийом і відмову', async ({ page }) => {
  const posts = [];
  await intake(page, { PathologyRead: 2 }, [REFERRAL], posts);
  await page.goto('/laboratory/pathology/intake');
  await expect(page.getByTestId('intakePanel')).toContainText('Немає права «Патоморфологія: Прийняти матеріал»');
  await page.getByTestId('scan-1').click();
  await page.getByTestId('scan-2').click();
  await expect(page.getByTestId('acceptBtn')).toBeDisabled();
  await expect(page.getByTestId('rejectBtn')).toBeDisabled();
});

test('прийом ПГД: медсестра без права перегляду бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'PHLEBOTOMIST', clinic: { modules: {} } });
  await page.goto('/laboratory/pathology/intake');
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
});

const CASE_ID = '0a292000-0000-4000-8000-000000000001';
const CASE_ROW = {
  id: CASE_ID, caseNo: 'ПГД-26-0007', orderNumber: '2611-000107', patient: 'Журнальна Олена', kind: 'CONSULT', kindLabel: 'Консультація готових препаратів', source: 'PARTNER', sourceLabel: 'Клініка-партнер',
  department: null, cito: false, stage: 'MICRO', stageLabel: 'Мікроскопія й опис', stageIndex: 7, receivedAt: '2026-11-23T08:00:00Z', slaDueAt: '2026-11-30T08:00:00Z', overdue: false,
  citoMinutes: null, blocks: 1, slides: 3, ihcInWork: 0
};
const CITO_ROW = { ...CASE_ROW, id: '0a292000-0000-4000-8000-000000000002', caseNo: 'ПГД-26-0008', kind: 'CITO', kindLabel: 'Термінова інтраопераційна (CITO)', cito: true, stage: 'RCV', stageLabel: 'Прийнято', stageIndex: 0, citoMinutes: 7 };
const CASE_CARD = {
  id: CASE_ID, caseNo: 'ПГД-26-0007', orderNumber: '2611-000107', status: 'RECEIVED', intakeStatus: 'ACCEPTED', kind: 'CONSULT', kindLabel: 'Консультація готових препаратів', cito: false,
  source: 'PARTNER', sourceLabel: 'Клініка-партнер', department: null, patient: { id: 'p1', name: 'Журнальна Олена', birthday: '1971-05-14' },
  receivedAt: '2026-11-23T08:00:00Z', slaDueAt: '2026-11-30T08:00:00Z', overdue: false, stage: 'MICRO', stageLabel: 'Мікроскопія й опис', price: 630,
  stages: [{ code: 'RCV', label: 'Прийнято', done: true }, { code: 'GROSS', label: 'Вирізка', done: true }, { code: 'MICRO', label: 'Мікроскопія й опис', current: true }, { code: 'SIGNED', label: 'Підписано' }],
  citoTimer: null, cyto: null, referral: { form014: null, referringDoctor: 'Мельник О. П.', biopsyKindLabel: 'первинна', clinicalData: 'Консультація', external: { institution: 'ПАВ м. Житомир', number: '77/26', slides: 3, blocks: 1 } },
  priorSignedCases: [], doubleSign: { awaitingSecondSignature: false },
  objects: [{ id: 'o1', mark: 'К', blocks: [{ id: 'b1', code: '77-А', isExternal: true, barcode: 'PB00000001', status: 'IN_WORK', stage: 'STAIN', track: 'STANDARD', pieces: 0,
    slides: [{ id: 's1', code: '77-1', stainMethod: 'Гематоксилін-еозин (Г-Е)', status: 'READY', barcode: 'PS00000002', isExternal: true }] }] }],
  totals: { pieces: 0, blocks: 1, slides: 1, stains: ['Гематоксилін-еозин (Г-Е)'] }, versions: [], citoNotices: [],
  stageLog: [{ stage: 'RCV', stageLabel: 'Прийнято', performedByName: 'Реєстратор Тест', performedAt: '2026-11-23T08:00:00Z', comment: 'Контейнерів: 1' }],
  events: [{ event: 'RECEIVED', at: '2026-11-23T08:00:00Z', payload: '{"caseNo":"ПГД-26-0007","slaDueAt":"2026-11-30T08:00:00Z"}' }]
};

async function journal (page, rights, labRole) {
  const queries = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole, clinic: { modules: {} }, api: {} });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const url = new URL(route.request().url());
    if (url.pathname === '/api/v1/lab/pathology/cases') {
      const q = url.searchParams.get('q') || '';
      queries.push({ q, stage: url.searchParams.get('stage'), group: url.searchParams.get('group') });
      const items = q === 'PS00000002' ? [CASE_ROW] : q ? [] : [CITO_ROW, CASE_ROW];
      return route.fulfill({ json: { tiles: { RCV: 1, MICRO: 1 }, total: 2, inWork: 2, overdue: 0, cito: 1, lab: 0, incoming: 0, items } });
    }
    if (url.pathname === `/api/v1/lab/pathology/cases/${CASE_ID}`) return route.fulfill({ json: CASE_CARD });
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
  return queries;
}

test('журнал ПГД: пошук за штрихкодом скельця знаходить справу, рядок відкриває картку справи', async ({ page }) => {
  const queries = await journal(page, { PathologyRead: 2 }, 'LAB_TECHNICIAN');
  await page.goto('/laboratory/pathology');
  const table = page.getByTestId('pathCasesTable');
  await expect(table).toContainText('ПГД-26-0008');
  await expect(table.getByTestId('citoTimer')).toContainText('7 хв від надходження');
  await expect(page.getByTestId('tile-cito')).toContainText('1');
  await page.getByTestId('pathSearch').fill('PS00000002');
  await expect(table).not.toContainText('ПГД-26-0008');
  await expect(table).toContainText('ПГД-26-0007');
  expect(queries.some(x => x.q === 'PS00000002' && x.group === 'hist')).toBeTruthy();
  await table.getByText('ПГД-26-0007').click();
  await expect(page).toHaveURL(new RegExp(`/laboratory/pathology/cases/${CASE_ID}$`));
  const card = page.getByTestId('pathologyCasePage');
  await expect(card).toContainText('Справа ПГД-26-0007');
  await expect(page.getByTestId('caseStages')).toContainText('Мікроскопія й опис');
  await page.getByTestId('blocksTabBtn').click();
  await expect(page.getByTestId('blocksTab')).toContainText('77-А');
  await expect(page.getByTestId('blocksTab')).toContainText('PB00000001');
  await page.getByTestId('eventsTabBtn').click();
  await expect(page.getByTestId('eventsTab')).toContainText('Матеріал прийнято');
  await expect(page.getByTestId('eventsTab')).toContainText('Контейнерів: 1');
});

test('журнал ПГД: термінові справи відкриваються окремим журналом з таймером', async ({ page }) => {
  const queries = await journal(page, { PathologyRead: 2 }, 'LAB_DOCTOR');
  await page.goto('/laboratory/pathology/cito');
  await expect(page.getByTestId('pathologyCasesPage')).toContainText('Термінові інтраопераційні');
  await expect(page.getByTestId('pathSearch')).toHaveCount(0);
  expect(queries.some(x => x.stage === 'cito')).toBeTruthy();
});

test('кур\'єр відкриває журнал патоморфології за адресою і бачить «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/pathology');
  const denied = page.getByTestId('accessDenied');
  await expect(denied).toBeVisible();
  await expect(denied).toContainText('Недостатньо прав');
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
});

const GROSS_CARD = {
  ...CASE_CARD, id: CASE_ID, kind: 'BIOPSY', kindLabel: 'Біопсія діагностична', stage: 'GROSS', stageLabel: 'Вирізка', macro: 'Фрагмент 2 см', templateName: null,
  objects: [{ id: 'o1', mark: '1', letter: 'A', description: 'Шлунок', remainderState: 'NONE', blocks: [] }], totals: { pieces: 0, blocks: 0, slides: 0, stains: [] }
};
const STAIN_CARD = {
  ...CASE_CARD, id: CASE_ID, kind: 'BIOPSY', kindLabel: 'Біопсія діагностична', stage: 'STAIN', stageLabel: 'Фарбування',
  objects: [{ id: 'o1', mark: '1', letter: 'A', description: 'Шлунок', blocks: [{ id: 'b1', code: 'A1', barcode: 'PB00000011', status: 'IN_WORK', stage: 'STAIN', track: 'STANDARD', pieces: 1,
    slides: [{ id: 's1', code: 'A1-1', stainMethod: 'Гематоксилін-еозин (Г-Е)', status: 'IN_WORK', isIhc: false, barcode: 'PS00000011' },
      { id: 's2', code: 'A1-2', stainMethod: 'ІГХ ER', status: 'IHC_IN_WORK', isIhc: true, marker: 'ER', barcode: 'PS00000012' }] }] }],
  totals: { pieces: 1, blocks: 1, slides: 2, stains: ['Гематоксилін-еозин (Г-Е)', 'ІГХ ER'] }
};

async function caseWith (page, card, rights, api = {}) {
  const posts = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    if (req.method() === 'GET' && path === `/api/v1/lab/pathology/cases/${CASE_ID}`) return route.fulfill({ json: card });
    if (req.method() !== 'GET') { posts.push({ method: req.method(), path, body: req.postDataJSON() }); return route.fulfill({ json: path.endsWith('/scan') ? { blockCode: 'A1', stageLabel: 'Покриття скла' } : card }); }
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
  return posts;
}

test('справа ПГД: вкладка вирізки зберігає блоки, «Завершити вирізку» чекає на патолога й асистента', async ({ page }) => {
  const posts = await caseWith(page, GROSS_CARD, { PathologyRead: 2, PathologyGrossSave: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  const gross = page.getByTestId('grossTab');
  await expect(gross).toBeVisible();
  await page.getByTestId('addBlock-1').click();
  await page.getByTestId('addBlock-1').click();
  await expect(gross).toContainText('Блоків 2');
  await expect(page.getByTestId('finishGross')).toBeDisabled();
  await page.getByTestId('saveGross').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].method).toBe('PUT');
  expect(posts[0].path).toBe(`/api/v1/lab/pathology/cases/${CASE_ID}/gross`);
  expect(posts[0].body.finish).toBe(false);
  expect(posts[0].body.objects[0].blocks).toEqual([{ pieces: 1, track: 'STANDARD', methods: ['HE'] }, { pieces: 1, track: 'STANDARD', methods: ['HE'] }]);
  await expect(page.getByTestId('additionalBtn')).toBeHidden();
});

test('справа ПГД: фарбування для всіх касет, ІГХ-скельце «Готове», покриття лише забарвленого скельця', async ({ page }) => {
  const posts = await caseWith(page, STAIN_CARD, { PathologyRead: 2, PathologyStageScan: 2, PathologyStageAdvance: 2, PathologySlideReady: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  const blocks = page.getByTestId('blocksTab');
  await expect(blocks).toBeVisible();
  await expect(page.getByTestId('cover-A1-1')).toBeEnabled();
  await expect(page.getByTestId('cover-A1-2')).toBeDisabled();
  await expect(page.getByTestId('additionalBtn')).toBeDisabled();
  await page.getByTestId('advanceAll').click();
  await page.getByTestId('ready-A1-2').click();
  await page.getByTestId('cover-A1-1').click();
  await expect.poll(() => posts.length).toBe(3);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/advance`, body: { stage: 'STAIN', performerId: null, device: null, count: null } });
  expect(posts[1].path).toBe('/api/v1/lab/pathology/slides/s2/ready');
  expect(posts[2]).toEqual({ method: 'POST', path: '/api/v1/lab/pathology/scan', body: { barcode: 'PS00000011', stage: 'COVER', performerId: null } });
});

const MICRO_CARD = {
  ...STAIN_CARD, stage: 'MICRO', stageLabel: 'Мікроскопія й опис', report: { micro: 'Пухлина {g}', conclusionText: 'Карцинома', icdoTopo: 'C50.4', icdoMorph: '8500/3', ihc: [{ marker: 'ER', slideId: 's2', resultText: 'позитивний', score: '8' }] },
  reflex: [{ panel: ['ER', 'PR'], missing: ['PR'], why: 'Рак молочної залози' }],
  doubleSign: { enabled: false, types: [], awaitingSecondSignature: false }
};
const CERT = { drfo: '3123456789', name: 'Лікар Тест', certSerial: 'DEMO-6789-KEP' };

test('справа ПГД: заготовки в мікроописі блокують підпис, після заповнення висновок зберігається з таблицею ІГХ', async ({ page }) => {
  const posts = await caseWith(page, MICRO_CARD, { PathologyRead: 2, PathologyReportSave: 2, PathologyReportSign: 2, PathologyReportPreliminary: 2, PathologyAdditionalStudy: 2 },
    { '/api/v1/lab/ehealth/session': { testCertificate: CERT } });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  const report = page.getByTestId('reportTab');
  await expect(report).toBeVisible();
  await expect(page.getByTestId('reflexBanner')).toContainText('ER, PR');
  await expect(page.getByTestId('reportPlaceholders')).toContainText('{g}');
  await expect(page.getByTestId('signBtn')).toBeDisabled();
  await page.getByTestId('microText').fill('Пухлина з помірним ступенем');
  await expect(page.getByTestId('reportPlaceholders')).toHaveCount(0);
  await expect(page.getByTestId('signBtn')).toBeEnabled();
  await page.getByTestId('saveReport').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].method).toBe('PUT');
  expect(posts[0].body.micro).toBe('Пухлина з помірним ступенем');
  expect(posts[0].body.icdoTopo).toBe('C50.4');
  expect(posts[0].body.ihc).toEqual([{ marker: 'ER', slideId: 's2', resultText: 'позитивний', score: '8' }]);
});

test('справа ПГД: попередній висновок у МІС і підпис з сертифікатом поточного лікаря', async ({ page }) => {
  const ready = { ...MICRO_CARD, report: { micro: 'Опис', conclusionText: 'Карцинома', icdoTopo: 'C50.4', icdoMorph: '8500/3', ihc: [{ marker: 'ER', slideId: 's2', resultText: 'позитивний', score: '8' }] } };
  const posts = await caseWith(page, ready, { PathologyRead: 2, PathologyReportSave: 2, PathologyReportSign: 2, PathologyReportPreliminary: 2 },
    { '/api/v1/lab/ehealth/session': { testCertificate: CERT } });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await page.getByTestId('prelimBtn').click();
  await page.getByTestId('prelimText').fill('Попередньо: карцинома');
  await page.getByTestId('prelimSend').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/report/preliminary`, body: { text: 'Попередньо: карцинома' } });
  await expect(page.getByTestId('signBtn')).toBeEnabled();
  await page.getByTestId('signBtn').click();
  await page.getByRole('button', { name: 'Підписати', exact: true }).click();
  await expect.poll(() => posts.length).toBe(3);
  expect(posts[1].path).toBe(`/api/v1/lab/pathology/cases/${CASE_ID}/report`);
  expect(posts[2]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/report/sign`, body: { signer: CERT, acknowledgePendingIhc: false } });
});

test('справа ПГД: без демонстраційного сертифіката «Підписати КЕП» відкриває вибір особистого ключа КЕП, а не мовчить', async ({ page }) => {
  const ready = { ...MICRO_CARD, report: { micro: 'Опис', conclusionText: 'Карцинома', icdoTopo: 'C50.4', icdoMorph: '8500/3', ihc: [{ marker: 'ER', slideId: 's2', resultText: 'позитивний', score: '8' }] } };
  const posts = await caseWith(page, ready, { PathologyRead: 2, PathologyReportSave: 2, PathologyReportSign: 2 },
    { '/api/v1/lab/ehealth/session': { mode: 'MEDLINK_QUEUE', simulated: false, demoStand: false, testCertificate: null } });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await page.getByTestId('signBtn').click();
  const keyDialog = page.getByTestId('batchSigningKeyDialog');
  await expect(keyDialog).toBeVisible();
  await expect(page.locator('body')).not.toContainText('Сертифікат КЕП недоступний');
  await keyDialog.getByTestId('batchSigningCancel').first().click();
  await expect(keyDialog).toHaveCount(0);
  await expect.poll(() => posts.length).toBe(1); // збережено висновок, підпису без ключа немає
  expect(posts[0].path).toBe(`/api/v1/lab/pathology/cases/${CASE_ID}/report`);
});

test('справа CITO: повідомлення в операційну лише з підтвердженням отримувача', async ({ page }) => {
  const cito = { ...MICRO_CARD, kind: 'CITO', cito: true, citoTimer: { targetMinutes: 20, minutes: 12, notifiedAt: null }, report: { micro: 'Опис', conclusionText: 'Злоякісна пухлина', icdoTopo: 'C50.4', icdoMorph: '8500/3', ihc: [] } };
  const posts = await caseWith(page, cito, { PathologyRead: 2, PathologyCitoNotice: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await expect(page.getByTestId('citoBar')).toContainText('12 хв');
  await page.getByTestId('citoNoticeBtn').click();
  await expect(page.getByTestId('citoText')).toHaveValue('Злоякісна пухлина');
  await page.getByTestId('citoPerson').fill('Хірург Петренко');
  await expect(page.getByTestId('citoFix')).toBeDisabled();
  await page.getByTestId('readBack').click();
  await page.getByTestId('citoFix').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].body).toEqual({ text: 'Злоякісна пухлина', notifiedPerson: 'Хірург Петренко', method: 'PHONE', readBack: true, repeat: false });
});

test('справа ПГД: без права підпису кнопка CITO і підпис недоступні', async ({ page }) => {
  const cito = { ...MICRO_CARD, kind: 'CITO', cito: true, citoTimer: { targetMinutes: 20, minutes: 3, notifiedAt: null } };
  await caseWith(page, cito, { PathologyRead: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await expect(page.getByTestId('citoNoticeBtn')).toBeDisabled();
  await expect(page.getByTestId('signBtn')).toBeDisabled();
  await expect(page.getByTestId('saveReport')).toBeDisabled();
});

const ARCHIVE_ROWS = [
  { id: 'ab1', code: 'A1', barcode: 'PB00000021', isExternal: false, status: 'ARCHIVED', statusLabel: 'В архіві', storageLocation: 'Шафа 2 · полиця 3', roomId: null, roomName: null, slides: 2, caseId: CASE_ID, caseNo: 'ПГД-26-0021', patient: 'Архівна Олена', kind: 'BIOPSY', issue: null, returnedAt: null },
  { id: 'ab2', code: 'B1', barcode: 'PB00000022', isExternal: false, status: 'ISSUED', statusLabel: 'Видано', storageLocation: null, roomId: null, roomName: null, slides: 1, caseId: CASE_ID, caseNo: 'ПГД-26-0022', patient: 'Видана Ірина', kind: 'BIOPSY',
    issue: { id: 'iss2', recipient: 'Онкодиспансер', purpose: 'Друга думка', issuedAt: '2026-11-01T08:00:00Z', dueBack: '2026-11-10T00:00:00Z', scope: 'INTERNAL', recipientUnit: 'Хірургія', overdue: true }, returnedAt: null }
];

async function archive (page, rights) {
  const calls = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole: 'REGISTRAR', clinic: { modules: {} }, api: {} });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const req = route.request();
    const url = new URL(req.url());
    calls.push({ method: req.method(), path: url.pathname, status: url.searchParams.get('status'), body: req.method() === 'GET' ? null : req.postDataJSON() });
    if (url.pathname === '/api/v1/lab/pathology/rooms') return route.fulfill({ json: [{ id: 'room1', code: 'ARC-1', name: 'Архів блоків' }] });
    if (url.pathname === '/api/v1/lab/pathology/archive') return route.fulfill({ json: url.searchParams.get('status') === 'overdue' ? [ARCHIVE_ROWS[1]] : ARCHIVE_ROWS });
    if (url.pathname.endsWith('/issue')) return route.fulfill({ json: { id: 'ab1', code: 'A1', status: 'ISSUED', issueId: 'iss1', actNo: 'АВ-261123-ABCDEF' } });
    return route.fulfill({ json: { id: 'ab1', code: 'A1' } });
  });
  return calls;
}

test('архів ПГД: видача з актом, місце зберігання, повернення й фільтр прострочених', async ({ page }) => {
  const calls = await archive(page, { PathologyRead: 2, PathologyBlockIssue: 2, PathologyBlockReturn: 2, PathologyBlockStorageSet: 2 });
  await page.goto('/laboratory/pathology/archive');
  const table = page.getByTestId('archiveTable');
  await expect(table).toContainText('ПГД-26-0021');
  await expect(table).toContainText('внутрішня · Хірургія');
  await expect(page.getByTestId('act-B1')).toHaveAttribute('href', /\/pathology\/issues\/iss2\/act\.pdf$/);
  await page.getByTestId('issue-A1').click();
  await expect(page.getByTestId('issueOk')).toBeDisabled();
  await page.getByTestId('issueRecipient').fill('Клініка «Здоров\'я»');
  await page.getByTestId('issueOk').click();
  await expect(page.locator('body')).toContainText('Акт видачі № АВ-261123-ABCDEF');
  const issue = calls.find(c => c.path.endsWith('/blocks/ab1/issue'));
  expect(issue.body).toMatchObject({ scope: 'EXTERNAL', recipient: 'Клініка «Здоров\'я»', purpose: 'Консультація' });
  await page.getByTestId('place-A1').click();
  await page.getByTestId('placeLocation').fill('Шафа 4');
  await page.getByTestId('placeOk').click();
  await expect.poll(() => calls.filter(c => c.method === 'PUT').length).toBe(1);
  expect(calls.find(c => c.method === 'PUT')).toMatchObject({ path: '/api/v1/lab/pathology/blocks/ab1/storage', body: { roomId: null, location: 'Шафа 4' } });
  await page.getByTestId('return-B1').click();
  await page.getByRole('button', { name: 'Прийняти назад' }).last().click();
  await expect.poll(() => calls.some(c => c.path === '/api/v1/lab/pathology/blocks/ab2/return')).toBeTruthy();
  await page.getByTestId('archiveStatus').getByText('Прострочено').click();
  await expect.poll(() => calls.some(c => c.path === '/api/v1/lab/pathology/archive' && c.status === 'overdue')).toBeTruthy();
  await expect(table).not.toContainText('ПГД-26-0021');
});

test('архів ПГД: без прав на видачу кнопки недоступні, без права перегляду — «Недостатньо прав»', async ({ page }) => {
  await archive(page, { PathologyRead: 2 });
  await page.goto('/laboratory/pathology/archive');
  await expect(page.getByTestId('issue-A1')).toBeDisabled();
  await expect(page.getByTestId('place-A1')).toBeDisabled();
  await expect(page.getByTestId('return-B1')).toBeDisabled();
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/pathology/archive');
  await expect(page.getByTestId('accessDenied')).toContainText('Недостатньо прав');
});

const DICT = {
  templates: [], topo: [{ code: 'C50.4', name: 'Верхньозовнішній квадрант молочної залози' }], morph: [{ code: '8500/3', name: 'Протокова карцинома' }], icd10: [], rejectReasons: [{ code: 'NO_LABEL', name: 'Контейнер без маркування' }],
  stains: [{ code: 'MGG', name: 'Май-Грюнвальд-Гімза', isIhc: false, price: 160 }, { code: 'PAP', name: 'Папаніколау', isIhc: false, price: 200 }],
  cytology: { materials: [{ code: 'GYN', name: 'Гінекологічний мазок' }], adequacy: [], categories: [], slidePrice: 160 }, prices: { firstBlock: 420, nextBlock: 140, cito: 900, ihcExtraDays: 3 }
};
const CYTO_CARD = {
  ...CASE_CARD, caseNo: 'ЦИТ-26-0003', kind: 'CYTO', kindLabel: 'Цитологія', stage: 'RCV', stageLabel: 'Прийом і приготування', cyto: { material: 'GYN', materialLabel: 'Гінекологічний мазок', prepared: null, screening: null },
  objects: [{ id: 'co1', mark: '1', letter: 'A', description: 'Мазок з шийки', blocks: [] }, { id: 'co2', mark: '2', letter: 'B', description: 'Мазок з каналу', blocks: [] }], totals: { pieces: 0, blocks: 0, slides: 0, stains: [] }
};

async function caseWithDict (page, card, rights, extra = {}) {
  const posts = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole: 'LAB_TECHNICIAN', clinic: { modules: {} }, api: {} });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    if (req.method() === 'GET' && path === '/api/v1/lab/pathology/dictionaries') return route.fulfill({ json: DICT });
    if (req.method() === 'GET' && path === '/api/v1/lab/pathology/staff') return route.fulfill({ json: { pathologists: [], assistants: [], current: null } });
    if (req.method() === 'GET' && path === `/api/v1/lab/pathology/cases/${CASE_ID}`) return route.fulfill({ json: card });
    if (req.method() === 'GET' && Object.prototype.hasOwnProperty.call(extra, path)) return route.fulfill({ json: extra[path] });
    if (req.method() !== 'GET') { posts.push({ method: req.method(), path, body: req.postDataJSON() }); return route.fulfill({ json: card }); }
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
  return posts;
}

test('цитологія: справа відкривається на приготуванні, сума за довідником методик, повторне приготування з причиною', async ({ page }) => {
  const posts = await caseWithDict(page, CYTO_CARD, { PathologyRead: 2, CytologyPrepare: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  const prep = page.getByTestId('prepPane');
  await expect(prep).toBeVisible();
  await expect(page.getByTestId('prepSum')).toContainText('400');
  await page.getByTestId('prepAdd-2').click();
  await expect(page.getByTestId('prepSum')).toContainText('600');
  await page.getByTestId('prepNote').fill('Рідинна основа');
  await page.getByTestId('prepareBtn').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/prepare`, body: { note: 'Рідинна основа', objects: [{ objectId: 'co1', slides: [{ method: 'PAP' }] }, { objectId: 'co2', slides: [{ method: 'PAP' }, { method: 'PAP' }] }] } });
});

test('цитологія: повторне приготування потребує права й причини', async ({ page }) => {
  const prepared = { ...CYTO_CARD, stage: 'STAIN', cyto: { ...CYTO_CARD.cyto, prepared: '2026-11-23T09:00:00Z' } };
  const posts = await caseWithDict(page, prepared, { PathologyRead: 2, CytologyPrepareRepeat: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=prep`);
  await expect(page.getByTestId('preparedBanner')).toContainText('Препарати приготовано');
  await page.getByTestId('repeatPrepBtn').click();
  await expect(page.getByTestId('repeatOk')).toBeDisabled();
  await page.getByTestId('repeatReason').fill('Мало клітин');
  await page.getByTestId('repeatOk').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/prepare-repeat`, body: { reason: 'Мало клітин', method: 'PAP' } });
});

test('цитологія: скринер позначає «Підозра», цитолог бачить позначку; без права кнопки недоступні', async ({ page }) => {
  const micro = { ...CYTO_CARD, stage: 'MICRO', cyto: { ...CYTO_CARD.cyto, prepared: '2026-11-23T09:00:00Z' } };
  const posts = await caseWithDict(page, micro, { PathologyRead: 2, CytologyScreening: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await expect(page.getByTestId('screeningCard')).toBeVisible();
  await page.getByTestId('screenNote').fill('Дискаріоз');
  await page.getByTestId('screenSuspect').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/screening`, body: { assessment: 'SUSPECT', note: 'Дискаріоз' } });

  const marked = { ...micro, cyto: { ...micro.cyto, screening: { assessment: 'SUSPECT', note: 'Дискаріоз', by: 'Скринер Тест', at: '2026-11-23T10:00:00Z' } } };
  await caseWithDict(page, marked, { PathologyRead: 2, PathologyReportSave: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=report`);
  await expect(page.getByTestId('screeningMark')).toContainText('Підозра · Скринер Тест');
  await expect(page.getByTestId('screenNormal')).toBeDisabled();
});

const SIGNED_CARD = {
  ...STAIN_CARD, stage: 'SIGNED', stageLabel: 'Підписано', status: 'RELEASED', signedAt: '2026-11-23T12:00:00Z', referral: { ...CASE_CARD.referral, resultEmail: 'onco@example.org' },
  report: { micro: 'Опис', conclusionText: 'Карцинома', ihc: [] }, versions: [{ id: 'v1', version: 1, kind: 'MAIN', kindLabel: 'Основний висновок', conclusionText: 'Карцинома', signedByName: 'Лікар Тест', signedAt: '2026-11-23T12:00:00Z' }]
};
const FORM = {
  signed: true, isCytology: false,
  side1: { '1. Заклад, що направляє': 'КНП «Обласний онкологічний центр»', '3. Пацієнт (ПІБ, стать, дата народження)': 'Журнальна Олена, жін., 14.05.1971' },
  side2: { '10. № справи': 'ПГД-26-0007', '18. Патогістологічний висновок': 'Карцинома\nМКХ-О: C50.4, 8500/3', 'Лікар-патологоанатом': 'Лікар Тест (КЕП)' }
};

test('справа ПГД: підписаний висновок — розсилка на пошту, друк 014/о обох сторін', async ({ page }) => {
  const posts = await caseWithDict(page, SIGNED_CARD, { PathologyRead: 2, PathologyReportDispatch: 2 }, { [`/api/v1/lab/pathology/cases/${CASE_ID}/form014`]: FORM });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=report`);
  await page.getByTestId('dispatchBtn').click();
  await expect(page.getByTestId('dispatchAddress')).toHaveValue('onco@example.org');
  await page.getByTestId('dispatchAddress').fill('не-адреса');
  await expect(page.getByTestId('dispatchOk')).toBeDisabled();
  await page.getByTestId('dispatchAddress').fill('surgeon@example.org');
  await page.getByTestId('dispatchOk').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: `/api/v1/lab/pathology/cases/${CASE_ID}/dispatch`, body: { address: 'surgeon@example.org' } });
  await page.getByTestId('printTabBtn').click();
  const print = page.getByTestId('printTab');
  await expect(print).toContainText('КНП «Обласний онкологічний центр»');
  await expect(print).toContainText('Лікар Тест (КЕП)');
  await expect(page.getByTestId('formSheet')).toHaveCount(2);
  await expect(page.getByTestId('formUnsigned')).toHaveCount(0);
  await expect(page.getByTestId('printBoth')).toHaveAttribute('href', new RegExp(`/pathology/cases/${CASE_ID}/form014\\.pdf\\?sides=1,2$`));
  await expect(page.getByTestId('printSide2')).toHaveAttribute('href', /form014\.pdf\?sides=2$/);
});

test('справа ПГД: утилізація скельця з причиною й новим скельцем; без права — недоступна', async ({ page }) => {
  const posts = await caseWithDict(page, STAIN_CARD, { PathologyRead: 2, PathologySlideDispose: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await page.getByTestId('dispose-A1-1').click();
  await expect(page.getByTestId('disposeOk')).toBeDisabled();
  await page.getByTestId('disposeReason').fill('Брак зрізу');
  await page.getByTestId('disposeRecreate').click();
  await page.getByTestId('disposeOk').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ method: 'POST', path: '/api/v1/lab/pathology/slides/s1/dispose', body: { reason: 'Брак зрізу', recreate: true } });
  await caseWithDict(page, SIGNED_CARD, { PathologyRead: 2 });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=blocks`);
  await expect(page.getByTestId('dispose-A1-1')).toBeDisabled();
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=report`);
  await expect(page.getByTestId('dispatchBtn')).toBeDisabled();
});

test('журнал цитології: плитки аналітики лише з правом перегляду аналітики', async ({ page }) => {
  const an = { total: 4, signed: 2, unsatisfactory: 1, unsatisfactoryShare: 50, screened: 2, mismatches: 1, mismatchShare: 50, tatMedianHours: 26.5 };
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2, PathologyJournalRead: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} },
    api: { '/api/v1/lab/pathology/cytology/analytics': an, '/api/v1/lab/pathology/cases': { tiles: {}, total: 0, items: [] } } });
  await page.goto('/laboratory/cytology');
  const tiles = page.getByTestId('cytoAnalytics');
  await expect(tiles).toContainText('1 (50%)');
  await expect(tiles).toContainText('1 з 2 (50%)');
  await expect(tiles).toContainText('26,5 год');
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} },
    api: { '/api/v1/lab/pathology/cytology/analytics': an, '/api/v1/lab/pathology/cases': { tiles: {}, total: 0, items: [] } } });
  await page.goto('/laboratory/cytology');
  await expect(page.getByTestId('pathologyCasesPage')).toBeVisible();
  await expect(page.getByTestId('cytoAnalytics')).toHaveCount(0);
});

test('довідники патоморфології: вкладки довідників і МКХ-О лише для перегляду; прийом бере причини відмови з довідника', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2, PathologyIntakeReject: 2, DictionaryEntryUpdate: 2, DictionaryEntryCreate: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} },
    api: { '/api/v1/lab/pathology/dictionaries': DICT, '/api/v1/lab/dictionaries/path-methods': { items: [{ id: 'm1', code: 'PAP', name: 'Папаніколау', isIhc: false, price: 200, isActive: true }], total: 1 }, '/api/v1/lab/pathology/incoming': [UNLABELLED] } });
  await page.goto('/laboratory/pathology/dictionaries');
  await expect(page.getByTestId('pathologyDictionariesPage')).toContainText('Папаніколау');
  await page.getByTestId('pathTab-topo').click();
  await expect(page.getByTestId('icdoTable')).toContainText('Верхньозовнішній квадрант молочної залози');
  await page.getByTestId('pathTab-path-prices').click();
  await expect(page.getByTestId('pathologyDictionariesPage')).toContainText('Тарифи');
  await page.goto('/laboratory/pathology/intake');
  await page.getByTestId('rejectBtn').click();
  await page.getByTestId('rejectReason').click();
  await expect(page.locator('.q-menu .q-item').filter({ hasText: 'Контейнер без маркування' })).toBeVisible();
});

const EXT_CARD = {
  ...STAIN_CARD, stage: 'STAIN',
  objects: [{ id: 'o1', mark: '1', letter: 'A', description: 'Шлунок', blocks: [{ id: 'b1', code: 'A1', barcode: 'PB00000011', status: 'IN_WORK', stage: 'STAIN', track: 'STANDARD', pieces: 1, isExternal: false,
    slides: [{ id: 's1', code: 'A1-1', stainMethod: 'Гематоксилін-еозин (Г-Е)', status: 'READY', isIhc: false, barcode: 'PS00000011', wsi: { url: 'https://wsi.example.org/v/1', format: 'SVS', magnification: 40, scanner: 'Aperio' } },
      { id: 's2', code: 'A1-2', stainMethod: 'ІГХ ER', status: 'READY', isIhc: true, marker: 'ER', barcode: 'PS00000012', controlResult: null }] }] }]
};
const EXT_RIGHTS = { PathologyRead: 2, PathologyJournalRead: 2, PathologyStageAdvance: 2, PathologyWsiAttach: 2, PathologyWsiDetach: 2, PathologyIhcControlSet: 2, PathologyBlockSendOut: 2, PathologySendOutCancel: 2 };

async function extCase (page, rights, modules) {
  const calls = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: rights }, labRole: 'LAB_TECHNICIAN', clinic: { modules }, api: { '/api/v1/lab/performers': [{ id: 'perf1', name: 'Лабораторія «Геном»', kind: 'EXTERNAL', isActive: true }, { id: 'perf2', name: 'Власна', kind: 'INTERNAL', isActive: true }] } });
  await page.route('**/api/v1/lab/pathology/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname;
    calls.push({ method: req.method(), path, body: req.method() === 'GET' || req.method() === 'DELETE' ? null : req.postDataJSON() });
    if (path === `/api/v1/lab/pathology/cases/${CASE_ID}`) return route.fulfill({ json: EXT_CARD });
    if (path === '/api/v1/lab/pathology/dictionaries') return route.fulfill({ json: DICT });
    if (path === '/api/v1/lab/pathology/devices') return route.fulfill({ json: [{ id: 'd1', code: 'TP-1', name: 'Гістопроцесор Leica', kind: 'PROCESSOR', isActive: true }, { id: 'd2', code: 'ST-1', name: 'Автомат фарбування', kind: 'STAINER', isActive: true }] });
    if (path === '/api/v1/lab/pathology/send-outs') return route.fulfill({ json: [] });
    if (path === '/api/v1/lab/pathology/blocks/b1/history') return route.fulfill({ json: { blockId: 'b1', history: [{ stage: 'PROC', stageLabel: 'Проводка', executor: 'Лаборант Тест', device: 'Гістопроцесор Leica', performedAt: '2026-11-23T09:00:00Z' }] } });
    if (req.method() !== 'GET') return route.fulfill({ json: { id: 'x1' } });
    return route.fulfill({ status: 404, json: { title: 'Не знайдено', status: 404, detail: 'нема' } });
  });
  return calls;
}

test('розширення ПГД: цифрове скельце, контроль ІГХ, направлення блока, історія блока, пристрій на етапі', async ({ page }) => {
  const calls = await extCase(page, EXT_RIGHTS, {});
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  const select = page.getByTestId('deviceSelect');
  await expect(select).toBeVisible();
  await select.click();
  await expect(page.locator('.q-menu .q-item')).toHaveCount(1);
  await expect(page.locator('.q-menu .q-item')).toContainText('Автомат фарбування');
  await page.keyboard.press('Escape');
  await page.getByTestId('extTab').click();
  const panel = page.getByTestId('pathExtPanel');
  await expect(page.getByTestId('wsiOpen-A1-1')).toHaveAttribute('href', 'https://wsi.example.org/v/1');
  await expect(panel).toContainText('SVS · 40× · Aperio');
  await expect(page.getByTestId('blockHistory')).toContainText('Гістопроцесор Leica');
  await page.getByTestId('wsiEdit-A1-2').click();
  await page.getByTestId('wsiUrl').fill('https://wsi.example.org/v/2');
  await page.getByTestId('wsiMagnification').fill('20');
  await page.getByTestId('wsiSave').click();
  await expect.poll(() => calls.some(c => c.method === 'PUT' && c.path === '/api/v1/lab/pathology/slides/s2/wsi')).toBeTruthy();
  expect(calls.find(c => c.method === 'PUT').body).toMatchObject({ url: 'https://wsi.example.org/v/2', magnification: 20 });
  await page.getByTestId('controlFail-A1-2').click();
  await expect.poll(() => calls.some(c => c.path === '/api/v1/lab/pathology/slides/s2/control')).toBeTruthy();
  expect(calls.find(c => c.path === '/api/v1/lab/pathology/slides/s2/control').body).toEqual({ result: 'FAIL' });
  await page.getByTestId('sendOutBtn-A1').click();
  await page.getByTestId('sendOutPerformer').click();
  await expect(page.locator('.q-menu .q-item')).toHaveCount(1);
  await page.locator('.q-menu .q-item').filter({ hasText: 'Лабораторія «Геном»' }).click();
  await page.getByTestId('sendOutPurpose').fill('BRCA');
  await page.getByTestId('sendOutOk').click();
  await expect.poll(() => calls.some(c => c.path === '/api/v1/lab/pathology/blocks/b1/send-out')).toBeTruthy();
  expect(calls.find(c => c.path === '/api/v1/lab/pathology/blocks/b1/send-out').body).toEqual({ performerId: 'perf1', purpose: 'BRCA', externalNumber: null, note: null });
});

test('розширення ПГД: без прав дії недоступні; вимкнений модуль ховає вкладку, аналітика — «Модуль вимкнено»', async ({ page }) => {
  await extCase(page, { PathologyRead: 2, PathologyJournalRead: 2 }, {});
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}?tab=ext`);
  await expect(page.getByTestId('pathExtPanel')).toBeVisible();
  await expect(page.getByTestId('wsiEdit-A1-2')).toBeDisabled();
  await expect(page.getByTestId('controlPass-A1-2')).toBeDisabled();
  await expect(page.getByTestId('sendOutBtn-A1')).toBeDisabled();
  await extCase(page, EXT_RIGHTS, { pathology_ext: false });
  await page.goto(`/laboratory/pathology/cases/${CASE_ID}`);
  await expect(page.getByTestId('blocksTab')).toBeVisible();
  await expect(page.getByTestId('extTab')).toHaveCount(0);
  await expect(page.getByTestId('deviceSelect')).toHaveCount(0);
  await page.goto('/laboratory/pathology/analytics');
  await expect(page.getByTestId('accessDenied')).toContainText('Модуль вимкнено');
});

test('аналітика якості ПГД: підсумки, терміни за типом матеріалу, якість і навантаження', async ({ page }) => {
  const seg = (count, m, p) => ({ count, medianHours: m, p90Hours: p });
  const a = {
    totals: { referrals: 12, accepted: 10, signed: 8, blocks: 21, slides: 40 },
    tat: [{ kind: 'BIOPSY', kindLabel: 'Біопсія діагностична', cases: 7, receiptToGross: seg(7, 2.5, 6), grossToSlides: seg(7, 20, 30), slidesToConclusion: seg(6, 18.5, 40), conclusionToIssue: seg(0), receiptToConclusion: seg(6, 48, 72) }],
    quality: { rejected: { count: 2, decided: 12, sharePercent: 16.7, byReason: [{ reason: 'Без маркування', count: 2, sharePercent: 100 }] }, citoDiscrepancy: { cases: 1, marked: 1, minor: 0, major: 1, sharePercent: 100 },
      addenda: { addenda: 3, changedDiagnosis: 1, changedDiagnosisSharePercent: 33.3 }, recuts: { slides: 40, recut: 2, sharePercent: 5 }, ihcControl: { controls: 4, failed: 1, failSharePercent: 25 } },
    workload: { pathologists: [{ id: 'p1', name: 'Лікар Тест', cases: 8, blocks: 20, slides: 38, signed: 8 }], technicians: [] }
  };
  const queries = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyJournalRead: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: {} });
  await page.route('**/api/v1/lab/pathology/analytics**', route => { const u = new URL(route.request().url()); queries.push(Object.fromEntries(u.searchParams)); return route.fulfill({ json: a }); });
  await page.goto('/laboratory/pathology/analytics');
  await expect(page.getByTestId('pathAnalyticsTotals')).toContainText('12');
  await expect(page.getByTestId('pathAnalyticsTat')).toContainText('48 / 72 (6)');
  await expect(page.getByTestId('pathAnalyticsTat')).toContainText('18,5 / 40 (6)');
  await expect(page.getByTestId('pathAnalyticsQuality')).toContainText('2 із 12 (16.7%)');
  await expect(page.getByTestId('pathAnalyticsQuality')).toContainText('значна: 1');
  await expect(page.getByTestId('pathAnalyticsWorkload')).toContainText('Лікар Тест');
  expect(queries[0].from).toMatch(/^\d{4}-\d{2}-\d{2}$/);
  await page.getByTestId('pathAnalyticsFrom').fill('2026-11-01');
  await page.getByTestId('pathAnalyticsRefresh').click();
  await expect.poll(() => queries.some(q => q.from === '2026-11-01')).toBeTruthy();
});

test('довідник пристроїв обробки: вкладка з модулем і правом, додавання пристрою', async ({ page }) => {
  const posts = [];
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2, PathologyJournalRead: 2, PathologyDeviceEdit: 2, DictionaryEntryUpdate: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: { '/api/v1/lab/pathology/dictionaries': DICT } });
  await page.route('**/api/v1/lab/pathology/devices**', route => {
    if (route.request().method() === 'POST') { posts.push(route.request().postDataJSON()); return route.fulfill({ json: { id: 'd9' } }); }
    return route.fulfill({ json: [{ id: 'd1', code: 'TP-1', name: 'Гістопроцесор Leica', kind: 'PROCESSOR', kindLabel: 'гістопроцесор', isActive: false }] });
  });
  await page.goto('/laboratory/pathology/dictionaries');
  await page.getByTestId('pathTab-path-devices').click();
  const table = page.getByTestId('pathDevicesTable');
  await expect(table).toContainText('Гістопроцесор Leica');
  await expect(table).toContainText('виведено');
  await page.getByTestId('deviceAdd').click();
  await page.getByTestId('deviceCode').fill('MT-1');
  await page.getByTestId('deviceName').fill('Мікротом');
  await page.getByTestId('deviceSave').click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0]).toEqual({ code: 'MT-1', name: 'Мікротом', kind: 'OTHER' });
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2, DictionaryEntryUpdate: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} }, api: { '/api/v1/lab/pathology/dictionaries': DICT } });
  await page.goto('/laboratory/pathology/dictionaries');
  await expect(page.getByTestId('pathTab-path-methods')).toBeVisible();
  await expect(page.getByTestId('pathTab-path-devices')).toHaveCount(0);
});

test('меню: розділи патоморфології й цитології з лічильниками; без прав розділів немає', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { PathologyRead: 2, PathologyJournalRead: 2, DictionaryEntryUpdate: 2, ResultsRead: 2, OrdersRead: 2 } }, labRole: 'LAB_DOCTOR', clinic: { modules: {} },
    api: { '/api/v1/lab/worklist/summary': { pending: 0, cito: 4, pathologyIncoming: 3, pathologyCito: 1, pathologyOverdue: 2 } } });
  await page.goto('/laboratory/pathology');
  const drawer = page.locator('.q-drawer').first();
  await expect(drawer).toContainText('Патоморфологія');
  await expect(drawer).toContainText('Архів блоків і скелець');
  await expect(drawer).toContainText('Аналітика якості');
  await expect(drawer).toContainText('Прийом цитології');
  await expect(drawer).toContainText('Довідники патоморфології');
  await expect(drawer.locator('.q-item').filter({ hasText: 'Прийом матеріалу' })).toContainText('3');
  await expect(drawer.locator('.q-item').filter({ hasText: 'Термінові інтраопераційні' })).toContainText('1');
  await expect(drawer.locator('.q-item').filter({ hasText: 'Журнал справ' })).toContainText('2');
  await drawer.locator('.q-item').filter({ hasText: 'Прийом матеріалу' }).locator('.q-badge').hover();
  await expect(page.locator('.q-tooltip').filter({ hasText: 'Направлень у черзі прийому' })).toBeVisible();
  await drawer.locator('.q-item').filter({ hasText: 'Термінові інтраопераційні' }).locator('.q-badge').hover();
  await expect(page.locator('.q-tooltip').filter({ hasText: 'Термінових справ у роботі' })).toBeVisible();
  const orders = drawer.locator('.q-item').filter({ hasText: 'Реєстрація направлень' });
  await expect(orders.locator('.q-badge')).toHaveText('4');
  await orders.locator('.q-badge').hover();
  await expect(page.locator('.q-tooltip').filter({ hasText: 'Термінові направлення' })).toBeVisible();
  await drawer.locator('.q-item').filter({ hasText: 'Прийом цитології' }).click();
  await expect(page).toHaveURL(/\/laboratory\/pathology\/intake\?kind=cyto$/);
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/dashboard');
  await expect(page.locator('.q-drawer').first()).not.toContainText('Патоморфологія');
  await expect(page.locator('.q-drawer').first()).not.toContainText('Цитологія');
});
