/**
 * Допоміжні функції E2E: перемикання «Працюю як…», очікування завантаження, вибір у q-select.
 */
const { expect } = require('@playwright/test');

async function switchRole (page, role) {
  const users = JSON.parse(process.env.E2E_TEST_USERS || '{}');
  if (!users[role]) throw new Error(`E2E_TEST_USERS: немає тестового користувача для ролі ${role}`);
  await page.setExtraHTTPHeaders({ 'X-Test-User': users[role] });
  const me = page.waitForResponse(r => new URL(r.url()).pathname === '/api/v1/lab/context/me');
  await page.reload();
  const body = await (await me).json();
  expect(body.employee && body.employee.labRoles).toContain(role);
  await waitIdle(page);
}

/** Обирає опцію q-select за текстом */
async function pickOption (page, selectLocator, text) {
  await selectLocator.click();
  const opt = page.locator('.q-menu .q-item').filter({ hasText: text }).first();
  await expect(opt).toBeVisible();
  await opt.click();
}

/** Чекає, поки зникнуть індикатори завантаження таблиць */
async function waitIdle (page) {
  await page.waitForLoadState('networkidle');
  await page.waitForTimeout(300);
}

async function expectNotify (page, text) {
  await expect(page.locator('.q-notification').filter({ hasText: text }).first()).toBeVisible({ timeout: 8000 });
}

module.exports = { switchRole, pickOption, waitIdle, expectNotify };
