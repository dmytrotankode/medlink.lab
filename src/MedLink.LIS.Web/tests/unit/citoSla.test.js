import test from 'node:test';
import assert from 'node:assert/strict';
import { citoRemainingMinutes, citoBadge } from '../../src/utils/citoSla.js';

const now = Date.parse('2026-11-27T10:00:00Z');

test('залишок хвилин до строку CITO', () => {
  assert.equal(citoRemainingMinutes('2026-11-27T10:30:00Z', now), 30);
  assert.equal(citoRemainingMinutes('2026-11-27T09:55:00Z', now), -5);
  assert.equal(citoRemainingMinutes(null, now), null);
  assert.equal(citoRemainingMinutes('не дата', now), null);
});

test('бейдж: залишок, попередження менше 10 хв, прострочено', () => {
  assert.deepEqual(citoBadge('2026-11-27T10:30:00Z', now), { label: 'CITO · 30 хв', color: 'deep-orange-6', overdue: false });
  assert.equal(citoBadge('2026-11-27T10:05:00Z', now).color, 'orange-9');
  assert.deepEqual(citoBadge('2026-11-27T09:55:00Z', now), { label: 'CITO · прострочено 5 хв', color: 'negative', overdue: true });
  assert.equal(citoBadge(null, now).label, 'CITO');
  assert.equal(citoBadge('2026-11-27T10:30:00Z', now, true).overdue, true);
});
