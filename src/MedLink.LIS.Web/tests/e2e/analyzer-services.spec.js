const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const AN1 = '0a250000-0000-4000-8000-000000000001';
const AN2 = '0a250000-0000-4000-8000-000000000002';

const MATRIX = {
  analyzers: [
    { id: AN1, code: 'G25-AN1', name: 'Гематологічний аналізатор 1', kind: 'ANALYZER', location: 'Каб. 101', avgTatMinutes: 30, isOnline: true, serviceStatus: 'ACTIVE', longOffline: false, lockouts: [], queue: 2 },
    { id: AN2, code: 'G25-AN2', name: 'Гематологічний аналізатор 2', kind: 'ANALYZER', location: 'Каб. 102', avgTatMinutes: 20, isOnline: false, serviceStatus: 'ACTIVE', longOffline: false, lockouts: [], queue: 0 }
  ],
  rows: [{
    mapId: 'm1', serviceCode: 'G25-IV1', serviceName: 'Загальний аналіз крові', profileId: 'p1', profileCode: 'G25PROF', profileName: 'ЗАК', mode: 'SELECTABLE', modeLabel: 'Лікар обирає (є обов\'язкові)', indicators: 2,
    readiness: 'READY', readinessLabel: 'Готово',
    cells: {
      [AN1]: { priority: 1, enabled: true, separate: false, partial: false, covered: 2, total: 2, unavailable: [] },
      [AN2]: { priority: null, enabled: true, separate: true, partial: true, covered: 1, total: 2, unavailable: [] }
    }
  }]
};

const CARD = {
  mapId: 'm1', serviceCode: 'G25-IV1', serviceName: 'Загальний аналіз крові', profileId: 'p1', profileCode: 'G25PROF', profileName: 'ЗАК', mode: 'SELECTABLE', readiness: 'READY',
  analyzers: [
    { id: AN1, name: 'Гематологічний аналізатор 1', kind: 'ANALYZER', location: 'Каб. 101', avgTatMinutes: 30, isOnline: true, longOffline: false, serviceStatus: 'ACTIVE', queue: 2, inService: true, enabled: true, priority: 1 },
    { id: AN2, name: 'Гематологічний аналізатор 2', kind: 'ANALYZER', location: 'Каб. 102', avgTatMinutes: 20, isOnline: false, longOffline: false, serviceStatus: 'ACTIVE', queue: 0, inService: false, enabled: true, priority: null }
  ],
  indicators: [
    { id: 't1', code: 'HGB', name: 'Гемоглобін', unit: 'г/л', isRequired: true, isDefault: true, analyzers: { [AN1]: { performs: true, analyzerCode: 'H', priority: null, locked: false }, [AN2]: { performs: true, analyzerCode: 'H2', priority: null, locked: false } } },
    { id: 't2', code: 'WBC', name: 'Лейкоцити', unit: '10^9/л', isRequired: false, isDefault: true, analyzers: { [AN1]: { performs: true, analyzerCode: 'W', priority: null, locked: false }, [AN2]: { performs: false, analyzerCode: null, priority: null, locked: false } } }
  ]
};

function api () {
  return {
    '/api/v1/lab/analyzer-services/matrix': MATRIX,
    '/api/v1/lab/mis/catalog/packages': [{ id: 'k1', code: 'G25-PKG', name: 'Пакет при госпіталізації', context: 'INPATIENT', purpose: 'Обстеження', isCito: true, items: [{ serviceCode: 'G25-IV1', indicators: ['HGB'] }] }],
    '/api/v1/lab/interventions': { total: 1, summary: { READY: 1 }, items: [{ id: 'i1', code: 'G25-IV1', name: 'Загальний аналіз крові', mapId: 'm1', profileName: 'ЗАК', mode: 'SELECTABLE', readiness: 'READY', readinessLabel: 'Готово', isPathology: false }] },
    '/api/v1/lab/analyzer-services/G25-IV1': { ...CARD, dryRun: true, affected: 0, card: CARD }
  };
}

test('матриця «Послуга ЄСОЗ × аналізатори» показує пріоритет і частину показників, картка зберігається після попереднього розрахунку', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api() });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && r.url().includes('/analyzer-services/G25-IV1')) puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/analyzer-services');
  const matrix = page.getByTestId('serviceMatrix');
  await expect(matrix).toContainText('Загальний аналіз крові');
  await expect(matrix).toContainText('Готово');
  await expect(matrix).toContainText('1');
  await expect(matrix).toContainText('окр.');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Послуги ЄСОЗ та аналізатори');
  await matrix.getByText('Загальний аналіз крові').click();
  const card = page.getByTestId('serviceCard');
  await expect(card).toBeVisible();
  await expect(card).toContainText('Гемоглобін');
  await card.getByTestId('saveServiceCard').click();
  await expect(page.getByTestId('serviceCard')).toHaveCount(0);
  expect(puts.length).toBe(2);
  expect(puts[0].dryRun).toBe(true);
  expect(puts[1].dryRun).toBeUndefined();
  expect(puts[1].analyzers.map(a => a.analyzerId)).toEqual([AN1]);
  expect(puts[1].indicators).toEqual([{ testCode: 'HGB', isRequired: true, isDefault: true }, { testCode: 'WBC', isRequired: false, isDefault: true }]);
});

test('профіль без права на перегляд послуг обладнання бачить «Недостатньо прав» і не бачить пункт меню', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'REGISTRAR', clinic: { modules: {} } });
  await page.goto('/laboratory/analyzer-services');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Послуги ЄСОЗ та аналізатори');
});
