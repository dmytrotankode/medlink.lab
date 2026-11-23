const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const ROW = {
  orderTestId: 'ot-calc-1', orderId: 'o-calc-1', orderNumber: '2611-000777', barcode: '1000000016', patientName: 'Розрахункова О. П.', patientAgeGender: '46 р., Ж',
  testCode: 'MCH', testName: 'Середній вміст гемоглобіну', value: '30.0', numericValue: 30.0, unit: 'пг', flag: 'NORMAL', status: 'RESULTED',
  orderStatus: 'IN_PROGRESS', isCalculated: true, formula: 'ROUND(HGB / RBC; 1)', allowedActions: []
};

function api (rows) {
  return { '/api/v1/lab/worklist': { items: rows, total: rows.length } };
}

test('розрахунковий показник позначено в журналі досліджень', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api([ROW, { ...ROW, orderTestId: 'ot-hgb-1', testCode: 'HGB', testName: 'Гемоглобін', value: '140', numericValue: 140, unit: 'г/л', isCalculated: false, formula: null }]) });
  await page.goto('/laboratory/workstation');
  const badges = page.getByTestId('badge-calc');
  await expect(badges).toHaveCount(1);
  await expect(badges.first()).toHaveText('розрах.');
  await expect(page.getByRole('row').filter({ hasText: 'MCH' }).getByTestId('badge-calc')).toHaveCount(1);
  await expect(page.getByRole('row').filter({ hasText: 'HGB' }).getByTestId('badge-calc')).toHaveCount(0);
});

const ALT = {
  ...ROW, orderTestId: 'ot-alt-1', testCode: 'ALT', testName: 'Аланінамінотрансфераза', value: '380', numericValue: 380, unit: 'Од/л', isCalculated: false, formula: null,
  dilutionFactor: 10, rerunCount: 1, outOfLinearity: false, status: 'RESULTED'
};

test('повтор, розведення й вихід за лінійність позначено в журналі досліджень', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api([ALT, { ...ALT, orderTestId: 'ot-alt-2', testCode: 'AST', testName: 'Аспартатамінотрансфераза', status: 'RERUN', dilutionFactor: null, plannedDilution: 10, outOfLinearity: true }]) });
  await page.goto('/laboratory/workstation');
  const alt = page.getByRole('row').filter({ hasText: 'Аланінамінотрансфераза' });
  await expect(alt.getByTestId('badge-dilution')).toHaveText('1:10');
  await expect(alt.getByTestId('badge-rerun')).toHaveText('повтор');
  const ast = page.getByRole('row').filter({ hasText: 'Аспартатамінотрансфераза' });
  await expect(ast.getByText('повтор з розведенням 1:10')).toBeVisible();
  await expect(ast.getByText('поза лінійністю')).toBeVisible();
  await expect(alt.getByText('поза лінійністю')).toHaveCount(0);
});

test('повтор із розведенням надсилає причину й коефіцієнт, некоректний коефіцієнт не дає підтвердити', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api([ALT]) });
  let body = null;
  await page.route('**/api/v1/lab/results/ot-alt-1/rerun', route => { body = route.request().postDataJSON(); return route.fulfill({ json: { ...ALT, status: 'RERUN', plannedDilution: 5 } }); });
  await page.goto('/laboratory/workstation');
  await page.getByRole('row').filter({ hasText: 'Аланінамінотрансфераза' }).locator('button').filter({ hasText: 'replay' }).click();
  const dialog = page.getByTestId('rerunDialog');
  await expect(dialog).toContainText('Повтор: ALT');
  await dialog.getByTestId('rerunDilution').fill('0.5');
  await expect(dialog.getByTestId('rerunConfirm')).toBeDisabled();
  await dialog.getByTestId('rerunDilution').fill('5');
  await dialog.getByTestId('rerunReason').fill('Сумнів у значенні');
  await dialog.getByTestId('rerunConfirm').click();
  await expect(dialog).toHaveCount(0);
  expect(body).toEqual({ reason: 'Сумнів у значенні', dilutionFactor: 5 });
  await expect(page.locator('.q-notification')).toContainText('з розведенням 1:5');
});

test('налаштування: автосписання реагентів і режим перевірки допусків зберігаються', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: {
    '/api/v1/lab/settings/lab': { name: 'Лабораторія', moduleReagents: true, reagentWriteOff: false, competencyCheckMode: 'OFF', reportTemplates: {} }
  } });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/settings/lab') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/admin/settings');
  await page.getByTestId('settingsReagentWriteOff').click();
  await page.getByTestId('settingsCompetencyMode').click();
  await page.locator('.q-menu .q-item').filter({ hasText: 'Верифікація лише з чинним допуском' }).click();
  await page.getByTestId('settingsSave').click();
  await expect.poll(() => puts.length).toBe(1);
  expect([puts[0].reagentWriteOff, puts[0].competencyCheckMode]).toEqual([true, 'STRICT']);
});

test('верифікація критичного без дзвінка: повідомлення веде до журналу викликів', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api: api([{ ...ROW, orderTestId: 'ot-k-1', testCode: 'K', testName: 'Калій', isCalculated: false, formula: null, flag: 'CRIT_HIGH', status: 'NEEDS_REVIEW', resultId: 'r-k-1' }]) });
  await page.route('**/api/v1/lab/results/ot-k-1/rerun', route => route.fulfill({ status: 409, json: { title: 'Конфлікт стану', status: 409, detail: 'Верифікація неможлива: для критичного результату (K) не зареєстровано телефонний дзвінок лікарю.', code: 'PANIC_CALL_REQUIRED' } }));
  await page.goto('/laboratory/workstation');
  await page.getByRole('row').filter({ hasText: 'Калій' }).locator('button').filter({ hasText: 'replay' }).click();
  await page.getByTestId('rerunDialog').getByTestId('rerunConfirm').click();
  const note = page.locator('.q-notification').filter({ hasText: 'не зареєстровано телефонний дзвінок' });
  await expect(note).toBeVisible();
  await note.getByRole('button', { name: 'Журнал викликів' }).click();
  await expect(page).toHaveURL(/\/laboratory\/validation/);
});
