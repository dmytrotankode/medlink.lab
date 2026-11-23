const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const ORDER_ID = '0a250000-0000-4000-8000-000000000101';
const AN1 = '0a250000-0000-4000-8000-000000000001';
const AN2 = '0a250000-0000-4000-8000-000000000002';

const INBOX = {
  total: 1, pending: 1, targetMinutes: 15,
  items: [{ orderId: ORDER_ID, orderNumber: '2611-000101', referralNumber: 'НП-G25-1', receivedAt: '2026-11-23T08:00:00Z', patientName: 'Направленська Марія', source: 'INPATIENT', sourceLabel: 'Стаціонар', department: 'Хірургія', bed: 'палата 3, ліжко 2', isCito: false, services: ['Загальний аналіз крові', 'Онкомаркер'], indicators: 2, distributionStatus: 'PROPOSED', state: 'Є показники без обладнання', pending: true, overdue: false }]
};

const PROPOSAL = {
  orderId: ORDER_ID, orderNumber: '2611-000101', referralNumber: 'НП-G25-1', patientName: 'Направленська Марія', source: 'INPATIENT', isUrgentCito: false, department: 'Хірургія', bed: 'палата 3, ліжко 2',
  distributionStatus: 'PROPOSED', state: 'Є показники без обладнання', requireDistributionConfirmation: true,
  items: [
    {
      itemId: 'i1', interventionCode: 'G25-CBC', interventionName: 'Загальний аналіз крові', status: 'ACTIVE', selectionSource: 'REFERRING_DOCTOR', split: false, splitWarning: null, wholeServiceAnalyzers: [],
      tests: [{ orderTestId: 't1', code: 'HGB', name: 'Гемоглобін', status: 'PENDING', isRequired: true, analyzerId: AN1, analyzer: 'Аналізатор 1', routingStatus: 'PROPOSED', routedBy: 'AUTO',
        candidates: [{ analyzerId: AN1, name: 'Аналізатор 1', priority: 1, queue: 0, avgTatMinutes: 30, available: true }, { analyzerId: AN2, name: 'Аналізатор 2', priority: 2, queue: 1, avgTatMinutes: 20, available: true }] }],
      notOrdered: ['WBC']
    },
    {
      itemId: 'i2', interventionCode: 'G25-TM', interventionName: 'Онкомаркер', status: 'ACTIVE', selectionSource: 'FIXED', split: false, splitWarning: null, wholeServiceAnalyzers: [],
      tests: [{ orderTestId: 't2', code: 'CA125', name: 'Онкомаркер', status: 'PENDING', isRequired: true, analyzerId: null, analyzer: null, routingStatus: 'NO_EQUIPMENT', routedBy: null, candidates: [] }],
      notOrdered: []
    }
  ]
};

function api () {
  return {
    '/api/v1/lab/distribution/inbox': INBOX,
    [`/api/v1/lab/distribution/${ORDER_ID}`]: PROPOSAL,
    [`/api/v1/lab/distribution/${ORDER_ID}/confirm`]: { proposal: { ...PROPOSAL, distributionStatus: 'CONFIRMED', state: 'Підтверджено' }, warnings: [] },
    '/api/v1/lab/mis/referrals': [{ orderId: ORDER_ID, orderNumber: '2611-000101', referralNumber: 'НП-G25-1', createdOn: '2026-11-23T08:00:00Z', patientName: 'Направленська Марія', source: 'INPATIENT', status: 'NEW', distributionStatus: 'PROPOSED', misStatus: 'В роботі', services: ['Загальний аналіз крові'] }]
  };
}

test('вхідні направлення: пропозиція розподілу підтверджується з рішенням для показника без обладнання, журнал МІС відкривається', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api() });
  const confirms = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().endsWith(`/distribution/${ORDER_ID}/confirm`)) confirms.push(r.postDataJSON()); });
  await page.goto('/laboratory/refs');
  await expect(page.getByTestId('labMenuDrawer')).toContainText('Вхідні направлення');
  await page.getByTestId('inbox-НП-G25-1').click();
  const panel = page.getByTestId('distributionPanel');
  await expect(panel).toContainText('Загальний аналіз крові');
  await expect(panel).toContainText('Без обладнання');
  await panel.locator('.q-select').filter({ hasText: 'Рішення' }).click();
  await page.locator('.q-menu').getByText('Відхилити').click();
  await page.getByTestId('confirmDistribution').click();
  await expect(page.locator('.q-notification')).toContainText('Розподіл підтверджено — тести в чергах приладів');
  expect(confirms).toEqual([{ noEquipment: [{ orderTestId: 't2', action: 'REJECT', reason: 'Немає обладнання' }] }]);
  await page.getByText('Журнал направлень МІС').click();
  await expect(page.locator('body')).toContainText('2611-000101');
  await expect(page.locator('body')).toContainText('Скасувати в МІС');
});

test('профіль без права на розподіл бачить «Недостатньо прав» і не бачить пункт «Вхідні направлення»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LOGISTICS_COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/refs');
  await expect(page.getByTestId('accessDenied')).toBeVisible();
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Вхідні направлення');
});
