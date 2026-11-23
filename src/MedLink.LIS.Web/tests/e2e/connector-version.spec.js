const { test, expect } = require('@playwright/test');
const { signedIn } = require('./stubbedSession');

const OUTDATED = {
  id: 'con-old', name: 'Старий ПК', hostName: 'OLD-PC', version: '3.9.0', status: 'ACTIVE', minVersion: '4.0.0', versionOutdated: true,
  versionWarning: 'Версія коннектора 3.9.0 застаріла. Мінімально підтримувана — 4.0.0. Оновіть коннектор на ПК лабораторії.'
};
const CURRENT = { id: 'con-new', name: 'Новий ПК', hostName: 'NEW-PC', version: '4.1.2', status: 'ACTIVE', minVersion: '4.0.0', versionOutdated: false, versionWarning: null };

test('застаріла версія коннектора видна у списку інсталяцій і в картці коннектора', async ({ page }) => {
  await signedIn(page, {
    rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} },
    api: {
      '/api/v1/lab/connectors': [OUTDATED, CURRENT],
      '/api/v1/lab/connectors/con-old': OUTDATED,
      '/api/v1/lab/connectors/con-new': CURRENT,
      '/api/v1/lab/analyzers': []
    }
  });
  await page.goto('/laboratory/analyzers');
  const table = page.getByTestId('connectorsTable');
  await expect(table).toContainText('3.9.0 (застаріла, потрібна 4.0.0+)');
  await expect(table.locator('td.text-negative')).toHaveCount(1);
  await expect(table).toContainText('4.1.2');
  await expect(table).not.toContainText('4.1.2 (застаріла');

  await table.locator('tr', { hasText: 'Старий ПК' }).locator('button').first().click();
  await expect(page.getByText('Застаріла версія')).toBeVisible();
  await expect(page.getByText('Мінімально підтримувана — 4.0.0')).toBeVisible();
});

test('актуальна версія коннектора не має позначки в картці', async ({ page }) => {
  await signedIn(page, {
    rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} },
    api: { '/api/v1/lab/connectors': [CURRENT], '/api/v1/lab/connectors/con-new': CURRENT, '/api/v1/lab/analyzers': [] }
  });
  await page.goto('/laboratory/analyzers');
  const table = page.getByTestId('connectorsTable');
  await expect(table).toContainText('4.1.2');
  await table.locator('tr', { hasText: 'Новий ПК' }).locator('button').first().click();
  await expect(page.getByText('Хост:')).toBeVisible();
  await expect(page.getByText('Застаріла версія')).toHaveCount(0);
});
