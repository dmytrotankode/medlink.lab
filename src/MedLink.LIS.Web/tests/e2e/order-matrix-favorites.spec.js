const { test, expect } = require('@playwright/test');

const { signedIn } = require('./stubbedSession');

const MATRIX = {
  generatedAt: '2026-11-24T08:00:00Z',
  sections: [{
    sectionId: 's-1', sectionCode: 'BIO', sectionName: 'Біохімія',
    categories: [{
      category: 'BIOCHEMISTRY',
      profiles: [{ id: 'p-1', code: 'PROF_A', name: 'Профіль А', price: 100 }],
      tests: [{ id: 't-1', code: 'GLU', name: 'Глюкоза', price: 50, biomaterial: 'Сироватка крові' }]
    }]
  }]
};
const FAVORITES = [{ id: 'f-1', employeeId: '0e5d0000-0000-4000-8000-000000000001', name: 'Обране', profileIds: ['p-1'], testIds: [], displayOrder: 1 }];

test('матриця призначень: обране читається наборами сервера і зберігається наборами', async ({ page }) => {
  await signedIn(page, {
    rights: { hasFullRights: true, operationRights: {} }, labRole: 'LAB_ADMIN', clinic: { modules: {} },
    api: { '/api/v1/lab/dictionaries/order-matrix': MATRIX, '/api/v1/lab/dictionaries/order-matrix/favorites': FAVORITES }
  });
  const puts = [];
  page.on('request', r => { if (r.method() === 'PUT' && new URL(r.url()).pathname === '/api/v1/lab/dictionaries/order-matrix/favorites') puts.push(r.postDataJSON()); });
  await page.goto('/laboratory/order-matrix');
  const matrix = page.getByTestId('orderMatrix');
  await expect(matrix.getByTestId('matrix-PROF_A').getByTestId('mxFavorite')).toHaveText('star');
  await expect(matrix.getByTestId('matrix-GLU').getByTestId('mxFavorite')).toHaveText('star_border');
  await matrix.getByTestId('matrix-GLU').getByTestId('mxFavorite').click();
  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]).toEqual([{ name: 'Обране', profileIds: ['p-1'], testIds: ['t-1'], displayOrder: 1 }]);
  await expect(matrix.getByTestId('matrix-GLU').getByTestId('mxFavorite')).toHaveText('star');
});
