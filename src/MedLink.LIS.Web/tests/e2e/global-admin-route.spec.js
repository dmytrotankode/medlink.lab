const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

test('профіль без прапора глобального адміністратора бачить «Недостатньо прав» на організаціях', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, isGlobalAdmin: false });
  await page.goto('/laboratory/admin/organizations');
  const denied = page.getByTestId('accessDenied');
  await expect(denied).toBeVisible();
  await expect(denied).toContainText('Недостатньо прав');
  await expect(page.getByTestId('globalAdminPage')).toHaveCount(0);
});

test('глобальний адміністратор відкриває організації без екрана «Недостатньо прав»', async ({ page }) => {
  await signedIn(page, { rights: { hasFullRights: false, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} }, isGlobalAdmin: true });
  await page.goto('/laboratory/admin/organizations');
  await expect(page.getByTestId('accessDenied')).toHaveCount(0);
  await expect(page.getByTestId('globalAdminPage')).toBeVisible();
});
