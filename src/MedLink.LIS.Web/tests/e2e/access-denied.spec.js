const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

test('профіль без права на перегляд результатів бачить «Недостатньо прав» замість робочого столу', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: { OrdersRead: 2 } }, labRole: 'LOGISTICS_COURIER', clinic: { modules: {} } });
  await page.goto('/laboratory/workstation');
  const denied = page.getByTestId('accessDenied');
  await expect(denied).toBeVisible();
  await expect(denied).toContainText('Недостатньо прав');
  await expect(denied).toContainText('Ваша роль');
  await expect(page.getByTestId('labMenuDrawer')).not.toContainText('Робочий стіл лаборанта');
});

test('адміністратор з усіма правами відкриває робочий стіл без екрана «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} } });
  await page.goto('/laboratory/workstation');
  await expect(page.locator('body')).toContainText('Робочий стіл лаборанта');
  await expect(page.getByTestId('accessDenied')).toHaveCount(0);
});

test('вимкнений модуль клініки показує «Модуль вимкнено» навіть адміністратору', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: { qc: false } } });
  await page.goto('/laboratory/quality-control');
  const denied = page.getByTestId('accessDenied');
  await expect(denied).toBeVisible();
  await expect(denied).toContainText('Модуль вимкнено');
});
