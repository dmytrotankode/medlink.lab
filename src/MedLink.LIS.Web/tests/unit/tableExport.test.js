import test from 'node:test';
import assert from 'node:assert/strict';
import { buildExportPayload, toCsv, safeFileName, isExportable } from '../../src/utils/tableExport.js';

const columns = [
  { name: 'name', label: 'Назва', field: 'name' },
  { name: 'qty', label: 'Кількість', field: r => r.qty },
  { name: 'when', label: 'Дата', field: 'when', format: v => v.slice(0, 10) },
  { name: 'actions', label: '', field: 'id' }
];
const rows = [{ id: 1, name: '=SUM(A1)', qty: 12.5, when: '2026-11-27T10:00:00Z' }, { id: 2, name: 'Інше; з крапкою', qty: 3, when: '2026-11-28T10:00:00Z' }];

test('службові колонки з діями в експорт не потрапляють', () => {
  assert.equal(isExportable(columns[3]), false);
  assert.equal(isExportable(columns[0]), true);
});

test('числові колонки отримують тип number, форматовані — текстом як на екрані', () => {
  const p = buildExportPayload({ title: 'Тест', format: 'xlsx', columns, rows });
  assert.deepEqual(p.columns.map(c => c.key), ['name', 'qty', 'when']);
  assert.equal(p.columns[1].type, 'number');
  assert.equal(p.columns[2].type, undefined);
  assert.equal(p.rows[0].when, '2026-11-27');
  assert.equal(p.rows[1].qty, 3);
});

test('запасний CSV: BOM, «;», захист від формул і лапки', () => {
  const csv = toCsv(buildExportPayload({ title: 'Тест', format: 'csv', columns, rows }));
  assert.ok(csv.startsWith('﻿Назва;Кількість;Дата\r\n'));
  assert.ok(csv.includes("'=SUM(A1);12.5;2026-11-27"));
  assert.ok(csv.includes('"Інше; з крапкою";3;2026-11-28'));
});

test('безпечне ім’я файлу з датою', () => {
  assert.match(safeFileName('Довідник: одиниці', 'xlsx'), /^Довідник-одиниці-\d{8}\.xlsx$/);
});
