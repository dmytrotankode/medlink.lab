import test from 'node:test';
import assert from 'node:assert/strict';
import { createScanner, normalizeScannerSettings, stripScanned } from '../../src/utils/barcodeScanner.js';
import { columnsForWidth, widthOf } from '../../src/utils/benchColumns.js';
import { normalizePrefs, debouncedSaver } from '../../src/utils/benchPrefs.js';
import { benchKeyAction } from '../../src/utils/benchKeys.js';
import { nextEmptyRow, nextUnreviewedRow } from '../../src/utils/worklistView.js';

const key = (k, extra) => ({ key: k, code: /^\d$/.test(k) ? 'Digit' + k : (k === 'Enter' ? 'Enter' : 'Key' + k.toUpperCase()), ...(extra || {}) });

test('сканер (швидкість): швидкий набір із Enter — штрихкод', () => {
  const s = createScanner({ mode: 'speed' });
  let t = 1000; let res = null;
  for (const ch of '1000048382') { res = s.feed(key(ch), t); t += 8; }
  res = s.feed(key('Enter'), t);
  assert.deepEqual(res, { type: 'scan', code: '1000048382', typed: 10 });
});

test('сканер (швидкість): повільний набір людини — не штрихкод', () => {
  const s = createScanner({ mode: 'speed' });
  let t = 1000; let res = null;
  for (const ch of '1000048382') { res = s.feed(key(ch), t); t += 120; }
  res = s.feed(key('Enter'), t);
  assert.equal(res, null);
});

test('сканер (швидкість): короткий швидкий код — не штрихкод', () => {
  const s = createScanner({ mode: 'speed', minLength: 6 });
  let t = 0;
  for (const ch of '123') { s.feed(key(ch), t); t += 5; }
  assert.equal(s.feed(key('Enter'), t), null);
});

test('сканер (префікс): F13 + символи + Enter — штрихкод, символи поглинаються', () => {
  const s = createScanner({ mode: 'prefix', prefixCode: 'F13' });
  assert.deepEqual(s.feed({ key: 'F13', code: 'F13' }, 0), { type: 'capture' });
  assert.deepEqual(s.feed(key('7'), 200), { type: 'capture' });
  assert.deepEqual(s.feed(key('A'), 400), { type: 'capture' });
  assert.deepEqual(s.feed(key('Enter'), 500), { type: 'scan', code: '7A', typed: 0 });
  assert.equal(s.feed(key('5'), 600), null);
});

test('налаштування сканера: хибні значення → типові', () => {
  assert.deepEqual(normalizeScannerSettings({ mode: 'x', minLength: 1, maxInterval: 5000 }), { mode: 'speed', prefixCode: 'F13', minLength: 6, maxInterval: 35 });
});

test('stripScanned прибирає набрані сканером символи з поля', () => {
  assert.equal(stripScanned('5,41000', '1000048382', 4), '5,4');
  assert.equal(stripScanned('5,4', '1000048382', 0), '5,4');
});

test('колонки: 1366 / 1600 / 1920 — без прокрутки, «Статус» завжди', () => {
  const w1366 = 1366 - 56 - 340 - 30;
  const w1600 = 1600 - 56 - 340 - 30;
  const w1920 = 1920 - 56 - 380 - 30;
  for (const w of [w1366, w1600, w1920]) {
    const r = columnsForWidth(w);
    assert.ok(widthOf(r.columns) <= w, `ширина ${w}`);
    assert.ok(r.columns.includes('status'));
    assert.ok(r.columns.includes('result'));
  }
  assert.ok(columnsForWidth(w1920).columns.includes('time'));
  const narrow = columnsForWidth(700);
  assert.ok(!narrow.columns.includes('time') && !narrow.columns.includes('prev'));
});

test('колонки: вимкнені користувачем не показуються навіть на широкому екрані', () => {
  const r = columnsForWidth(3000, ['norm']);
  assert.ok(r.columns.includes('norm'));
  assert.ok(!r.columns.includes('prev') && !r.columns.includes('time') && !r.columns.includes('source'));
});

test('налаштування: нормалізація й межі splitter', () => {
  const p = normalizePrefs({ mode: 'acc', splitter: 1000, queueNumber: 'journal', sound: false });
  assert.equal(p.mode, 'acc'); assert.equal(p.splitter, 480); assert.equal(p.queueNumber, 'journal'); assert.equal(p.sound, false);
  assert.equal(normalizePrefs({ mode: 'acc' }, 'verify').mode, 'md');
  assert.equal(normalizePrefs(null).mode, 'md');
});

test('налаштування: дебаунс пише лише останнє значення', async () => {
  const calls = [];
  const api = { setMyPreference: (k, v) => { calls.push([k, v.mode]); return Promise.resolve(); } };
  const save = debouncedSaver(api, 'bench', 10);
  save({ mode: 'tests' }); save({ mode: 'acc' });
  await new Promise(r => setTimeout(r, 40));
  assert.deepEqual(calls, [['bench.layout', 'acc']]);
});

test('клавіші: за event.code, однаково для розкладок', () => {
  assert.equal(benchKeyAction({ code: 'KeyK', ctrlKey: true }, 'grid', 'tech'), 'search');
  assert.equal(benchKeyAction({ code: 'Digit5' }, 'grid', 'tech'), 'typeStart');
  assert.equal(benchKeyAction({ code: 'Digit5' }, 'grid', 'doctor'), null);
  assert.equal(benchKeyAction({ code: 'Space' }, 'grid', 'doctor'), 'review');
  assert.equal(benchKeyAction({ code: 'Enter', ctrlKey: true }, 'grid', 'doctor'), 'verifyOrder');
  assert.equal(benchKeyAction({ code: 'ArrowDown' }, 'queue', 'tech'), 'queueDown');
  assert.equal(benchKeyAction({ code: 'ArrowDown' }, 'input', 'tech'), null);
  assert.equal(benchKeyAction({ code: 'ArrowDown', altKey: true }, 'input', 'tech'), 'nextOrder');
});

test('nextEmptyRow / nextUnreviewedRow', () => {
  const rows = [
    { orderTestId: 'a', status: 'RESULTED', value: '1' },
    { orderTestId: 'b', status: 'PENDING', value: null },
    { orderTestId: 'c', status: 'RESULTED', value: '2' }
  ];
  assert.equal(nextEmptyRow(rows, 'a').orderTestId, 'b');
  assert.equal(nextUnreviewedRow(rows, 'a', { c: false }).orderTestId, 'c');
  assert.equal(nextUnreviewedRow(rows, 'a', { c: true }), null);
});
