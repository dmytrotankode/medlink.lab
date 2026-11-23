const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const FULL = { hasFullRights: true, operationRights: {} };
const BASE = { analyzerTypeId: 1, analyzerTypeCode: 'MINDRAY240', protocol: 'HL7_ASK', connectionMode: 'TCP', tcpHost: '127.0.0.1', tcpPort: 5100, isActive: true, isOnline: false, parameterMap: [] };
const ACTIVE = { id: 'con-active', name: 'ПК активний', status: 'ACTIVE', lastHeartbeatAt: '2026-11-08T10:00:00Z' };
const NEW = { id: 'con-new', name: 'ПК новий', status: 'PENDING', lastHeartbeatAt: null };
const minutesAgo = m => new Date(Date.now() - m * 60000).toISOString();
const SILENT = { ...BASE, id: 'an-silent', code: 'SILENT1', name: 'Без журналу', connectorId: 'con-active', lastMessageAt: null };
const HEARD = { ...BASE, id: 'an-heard', code: 'HEARD1', name: 'З журналом', connectorId: 'con-active', isOnline: true, lastMessageAt: '2026-11-08T10:30:00Z' };
const LOST = { ...BASE, id: 'an-lost', code: 'LOST1', name: 'Втрачений зв’язок', connectorId: 'con-active', lastMessageAt: minutesAgo(30), lastError: 'Немає зв’язку з приладом 5 хв' };
const WAITING = { ...BASE, id: 'an-wait', code: 'WAIT1', name: 'Коннектор не активний', connectorId: 'con-new', lastMessageAt: null };
const BARE = { ...BASE, id: 'an-bare', code: 'BARE1', name: 'Без адреси', tcpHost: '', tcpPort: null, connectorId: null, lastMessageAt: '2026-11-08T10:30:00Z' };
const MANUAL = { ...BASE, id: 'an-manual', code: 'MANUAL', name: 'Ручна постановка', connectorId: null, lastMessageAt: null };
const ALL = [SILENT, HEARD, LOST, WAITING, BARE, MANUAL];

const stateRow = page => page.locator('tr').filter({ has: page.locator('td.text-grey-7', { hasText: 'Стан' }) });
const row = (page, name) => page.getByTestId('analyzersTable').locator('tbody tr', { hasText: name });

async function open (page, rights = FULL, extra = {}) {
  const api = { '/api/v1/lab/connectors': [ACTIVE, NEW], '/api/v1/lab/analyzers': ALL, ...extra };
  for (const a of ALL) api[`/api/v1/lab/analyzers/${a.id}`] = a;
  await signedIn(page, { rights, labRole: 'LAB_ADMIN', clinic: { modules: {} }, api });
  await page.goto('/laboratory/analyzers');
  await expect(row(page, 'Без журналу')).toBeVisible();
}

test('картка приладу без записів у журналі обміну не показує «останнє повідомлення»', async ({ page }) => {
  await open(page);
  await row(page, 'Без журналу').click();
  const state = stateRow(page);
  await expect(state).toContainText('Не в мережі');
  await expect(state).not.toContainText('останнє повідомлення');
});

test('картка приладу показує час останнього запису журналу обміну', async ({ page }) => {
  await open(page);
  await row(page, 'З журналом').click();
  await expect(stateRow(page)).toContainText('Онлайн');
  await expect(stateRow(page)).toContainText('останнє повідомлення');
});

test('стан, підключення та «Немає зв’язку … хв» рахуються від останнього повідомлення', async ({ page }) => {
  await open(page);
  await expect(row(page, 'Втрачений зв’язок')).toContainText('Немає зв’язку з приладом 30 хв');
  await expect(row(page, 'Втрачений зв’язок')).toContainText('TCP/IP: 127.0.0.1 : 5100');
  await expect(row(page, 'Втрачений зв’язок')).toContainText('HL7');
  await expect(row(page, 'Втрачений зв’язок')).not.toContainText('HL7_ASK');
  await expect(row(page, 'Коннектор не активний')).toContainText('Коннектор не підключено');
  await expect(row(page, 'Без адреси')).toContainText('Не налаштовано');
  await expect(row(page, 'Без адреси')).toContainText('Підключення не налаштовано');
  await expect(row(page, 'Без адреси')).not.toContainText('2026');
  await expect(row(page, 'Ручна постановка').locator('td').first()).toHaveText('—');
  await expect(row(page, 'Без журналу').locator('td').nth(1).locator('span[title="SILENT1"]')).toHaveText('Без журналу');
  const connectors = page.getByTestId('connectorsTable');
  await expect(connectors.locator('tr', { hasText: 'ПК новий' })).toContainText('Ще не підключався до сервера');
  await expect(connectors.locator('tr', { hasText: 'ПК активний' })).not.toContainText('Ще не підключався');
  await expect(connectors.locator('tr', { hasText: 'ПК активний' })).toContainText('Без журналу');
});

test('перевипуск ключа просить підтвердження', async ({ page }) => {
  let rotated = 0;
  await open(page);
  await page.route('**/api/v1/lab/connectors/con-active/rotate-key', route => { rotated++; return route.fulfill({ json: { connectorId: 'con-active', apiKey: 'NEW-KEY-1', note: 'Збережіть ключ' } }); });
  const connectors = page.getByTestId('connectorsTable');
  await connectors.locator('tr', { hasText: 'ПК активний' }).getByRole('button', { name: 'Перевипустити ключ' }).click();
  await expect(page.getByText('Старий ключ коннектора «ПК активний» перестане діяти')).toBeVisible();
  await page.getByRole('button', { name: 'Скасувати' }).click();
  expect(rotated).toBe(0);
  await connectors.locator('tr', { hasText: 'ПК активний' }).getByRole('button', { name: 'Перевипустити ключ' }).click();
  await page.getByRole('button', { name: 'Перевипустити', exact: true }).click();
  await expect(page.getByTestId('installKey')).toHaveText('NEW-KEY-1');
  expect(rotated).toBe(1);
});

test('без прав на зміни кнопки коннекторів і аналізаторів вимкнені з підказкою', async ({ page }) => {
  await open(page, { hasFullRights: false, operationRights: { ResultsRead: 2 } });
  await expect(page.getByTestId('connectorCreate')).toBeDisabled();
  await expect(page.getByTestId('analyzerCreate')).toBeDisabled();
  const active = page.getByTestId('connectorsTable').locator('tr', { hasText: 'ПК активний' });
  for (const name of ['Перевипустити ключ', 'Змінити коннектор', 'Вимкнути коннектор', 'Видалити коннектор']) await expect(active.getByRole('button', { name })).toBeDisabled();
  await expect(row(page, 'Без журналу').getByRole('button', { name: 'Змінити аналізатор' })).toBeDisabled();
  await expect(row(page, 'Без журналу').getByRole('button', { name: 'Видалити аналізатор' })).toBeDisabled();
  await expect(row(page, 'Без журналу').getByRole('button', { name: 'Симулятор повідомлення' })).toBeEnabled();
  await row(page, 'Без журналу').click();
  await expect(page.getByRole('button', { name: 'Редагувати' })).toBeDisabled();
});

test('з правами адміністратора кнопки змін доступні', async ({ page }) => {
  await open(page, { hasFullRights: false, operationRights: { ConnectorCreate: 2, ConnectorEdit: 2, ConnectorDisable: 2, ConnectorDelete: 2, ConnectorRotateKey: 2, AnalyzerCreate: 2, AnalyzerUpdate: 2, AnalyzerDelete: 2 } });
  await expect(page.getByTestId('connectorCreate')).toBeEnabled();
  await expect(page.getByTestId('analyzerCreate')).toBeEnabled();
  const active = page.getByTestId('connectorsTable').locator('tr', { hasText: 'ПК активний' });
  for (const name of ['Перевипустити ключ', 'Змінити коннектор', 'Вимкнути коннектор', 'Видалити коннектор']) await expect(active.getByRole('button', { name })).toBeEnabled();
  await expect(row(page, 'Без журналу').getByRole('button', { name: 'Змінити аналізатор' })).toBeEnabled();
});
