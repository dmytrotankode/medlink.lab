// node --test tests/unit  (чиста логіка лічильника без браузера)
import test from 'node:test';
import assert from 'node:assert/strict';
import { createCounter, playSignal } from '../../src/utils/differentialCounter.js';

const cells = [
  { code: 'SEG', key: '2' }, { code: 'LYMPH', key: '5' }, { code: 'NRBC', key: '*', excludedFromTotal: true }
];

test('кожні 50 — сигнал, на цілі — DONE і блокування', () => {
  const c = createCounter(cells, 100);
  for (let i = 0; i < 100; i++) c.press(i < 49 ? '2' : '5');
  assert.equal(c.state.events[49], 'FIFTY');
  assert.equal(c.state.events[99], 'DONE');
  assert.equal(c.press('2'), 'LOCKED');
  assert.equal(c.total(), 100);
});

test('Backspace знімає останню клітину і розблоковує', () => {
  const c = createCounter(cells, 10);
  for (let i = 0; i < 10; i++) c.press('2');
  assert.equal(c.press('Backspace'), 'UNDO');
  assert.equal(c.state.counts.SEG, 9);
  assert.equal(c.locked(), false);
});

test('нормобласти не входять у суму', () => {
  const c = createCounter(cells, 10);
  c.press('*'); c.press('*');
  assert.equal(c.total(), 0);
  assert.equal(c.state.counts.NRBC, 2);
});

test('розкладка користувача замінює клавішу', () => {
  const c = createCounter(cells, 10, { q: 'SEG' });
  assert.equal(c.press('q'), 'TICK');
  assert.equal(c.press('2'), 'UNKNOWN_KEY');
});

test('звук не падає без AudioContext', () => {
  assert.equal(playSignal('TICK', null), false);
});
