import test from 'node:test';
import assert from 'node:assert/strict';
import { pointFlag } from '../../src/utils/trendFlag.js';

test('значення нижче норми — LOW, а не HIGH (HGB 99 при 120–140)', () => {
  assert.equal(pointFlag({ value: 99, normLow: 120, normHigh: 140, flag: 'LOW', color: 'yellow' }), 'LOW');
  assert.equal(pointFlag({ value: 99, normLow: 120, normHigh: 140, flag: null, color: 'green' }), 'LOW');
});

test('значення вище норми — HIGH, критичне — CRIT_*', () => {
  assert.equal(pointFlag({ value: 150, normLow: 120, normHigh: 140, flag: 'HIGH', color: 'yellow' }), 'HIGH');
  assert.equal(pointFlag({ value: 60, normLow: 120, normHigh: 140, flag: 'CRIT_LOW', color: 'red' }), 'CRIT_LOW');
  assert.equal(pointFlag({ value: 60, normLow: 120, normHigh: 140, flag: 'ABNORMAL', color: 'red' }), 'CRIT_LOW');
});

test('у нормі — прапорець без змін', () => {
  assert.equal(pointFlag({ value: 130, normLow: 120, normHigh: 140, flag: 'NORMAL', color: 'green' }), 'NORMAL');
});
