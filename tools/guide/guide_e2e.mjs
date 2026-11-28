#!/usr/bin/env node
import fs from 'fs';
import path from 'path';
import os from 'os';
import { createRequire } from 'module';
import { fileURLToPath } from 'url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..', '..');
const SEED_DIR = path.join(root, 'src', 'MedLink.Guide', 'Seed');
const require = createRequire(path.join(root, 'src', 'MedLink.LIS.Web', 'package.json'));

const ROLE_IDS = {
  LAB_ADMIN: '0e000000-0000-0000-0000-000000000001',
  LAB_DOCTOR: '0e000000-0000-0000-0000-000000000002',
  LAB_TECHNICIAN: '0e000000-0000-0000-0000-000000000003',
  PHLEBOTOMIST: '0e000000-0000-0000-0000-000000000004',
  LOGISTICS_MAN: '0e000000-0000-0000-0000-000000000005',
  REGISTRAR: '0e000000-0000-0000-0000-000000000006',
  PATHOLOGIST: '0e000000-0000-0000-0000-00000000000d',
  HISTOTECHNICIAN: '0e000000-0000-0000-0000-00000000000e',
  SENIOR_NURSE: '0e000000-0000-0000-0000-00000000000f',
  COURIER: '0e000000-0000-0000-0000-000000000010',
  PATHOLOGY_REGISTRAR: '0e000000-0000-0000-0000-000000000011',
  FINANCIER: '0e000000-0000-0000-0000-000000000012',
  LAB_HEAD: '0e000000-0000-0000-0000-000000000013',
  QUALITY_MANAGER: '0e000000-0000-0000-0000-000000000014',
  BACTERIOLOGIST: '0e000000-0000-0000-0000-000000000015',
  AUDITOR: '0e000000-0000-0000-0000-000000000016'
};
const WAITING = ['Перехід…', 'Чекаю появи елемента…', 'Усе ще чекаю…'];
const DANGER = /вийти|вихід|logout/i;

const argv = process.argv.slice(2);
const A = {};
for (let i = 0; i < argv.length; i++) {
  const a = argv[i];
  if (!a.startsWith('--')) continue;
  const k = a.slice(2);
  const nxt = argv[i + 1];
  if (nxt === undefined || nxt.startsWith('--')) A[k] = true; else { A[k] = nxt; i++; }
}
if (typeof A.base !== 'string') { console.error('Вкажіть адресу стенда ЛІС: --base <URL>'); process.exit(2); }
const BASE = String(A.base).replace(/\/?$/, '/');
const STEP_TIMEOUT = +(A['step-timeout'] || 20000);
const [VW, VH] = String(A.viewport || '1440x900').split('x').map(Number);
const MODES = A.mode === 'auto' ? ['auto'] : A.mode === 'step' ? ['step'] : ['auto', 'step'];
const today = new Date().toISOString().slice(0, 10);
const OUT = path.resolve(root, String(typeof A.resume === 'string' ? A.resume : typeof A.out === 'string' ? A.out : path.join('artifacts', 'guide-e2e', today + (A['failed-only'] ? '-retry' : ''))));
const VARS = A.vars === 'none' ? {} : Object.assign({ barcode: '72532256' }, Object.fromEntries(String(typeof A.vars === 'string' ? A.vars : '').split(',').filter(Boolean).map(x => x.split('='))));
const sleep = ms => new Promise(r => setTimeout(r, ms));
const guard = (p, ms, fb = null) => Promise.race([p, new Promise(r => setTimeout(() => r(fb), ms))]);

function loadSeed () {
  const out = [];
  for (const f of fs.readdirSync(SEED_DIR).filter(x => x.endsWith('.json')).sort()) {
    const j = JSON.parse(fs.readFileSync(path.join(SEED_DIR, f), 'utf8').replace(/^﻿/, ''));
    for (const sc of j.scenarios || []) out.push({ file: f, folder: sc.folderCode || '', code: sc.code, caption: sc.caption, roles: sc.requiredRoles || [], startRoute: sc.startRoute || '', nSteps: (sc.steps || []).length });
  }
  return out;
}

function pickRole (sc) {
  for (const r of sc.roles) if (ROLE_IDS[r]) return r;
  return 'LAB_ADMIN';
}

function findChrome () {
  if (A.chrome && A.chrome !== true) return A.chrome;
  if (process.env.CHROME) return process.env.CHROME;
  const pw = path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'), 'ms-playwright');
  const cands = [];
  try {
    for (const d of fs.readdirSync(pw)) {
      if (!/^chromium-\d+$/.test(d)) continue;
      for (const sub of ['chrome-win64', 'chrome-win']) { const p = path.join(pw, d, sub, 'chrome.exe'); if (fs.existsSync(p)) cands.push(p); }
      const lin = path.join(pw, d, 'chrome-linux', 'chrome'); if (fs.existsSync(lin)) cands.push(lin);
    }
  } catch (e) { }
  cands.sort();
  return cands.length ? cands[cands.length - 1] : undefined;
}

function SNAP () {
  const host = document.getElementById('medlink-guide-host');
  const rt = host && host.shadowRoot;
  const g = window.MedLinkGuide && window.MedLinkGuide.instance;
  const run = g && g.player && g.player.run;
  const tip = rt && rt.querySelector('.tip');
  const hole = rt && rt.querySelector('.hole');
  const o = { run: null, tip: null, hole: null, url: location.pathname + location.search, vw: innerWidth, vh: innerHeight };
  if (run) { const st = run.scenario.steps[run.i] || {}; o.run = { i: run.i, n: run.scenario.steps.length, sid: st.id, hasAnchor: !!st.anchor, highlight: st.highlight, optional: !!st.optional }; }
  if (tip) {
    const q = s => { const e = tip.querySelector(s); return e ? e.textContent : ''; };
    o.tip = { title: q('.ttl'), cnt: q('.cnt'), warn: q('.warn'), hint: q('.hint'), btns: Array.prototype.map.call(tip.querySelectorAll('.ft button'), b => ({ t: b.textContent, d: b.disabled })) };
  }
  if (hole && hole.style.display !== 'none') {
    const r = hole.getBoundingClientRect();
    if (r.width > 0 && r.height > 0) o.hole = { x: r.x, y: r.y, w: r.width, h: r.height };
  }
  return o;
}

function UNDER (pt) {
  const els = document.elementsFromPoint(pt.x, pt.y).filter(e => e.id !== 'medlink-guide-host');
  const el = els[0];
  if (!el) return null;
  const c = el.closest('button, .q-btn, a, [role=button], .q-item, .q-tab, label') || el;
  return { disabled: !!(c.matches && (c.matches('[disabled],[aria-disabled="true"],.disabled,.q-btn--disable') || c.closest('.disabled,[aria-disabled="true"],.q-btn--disable'))), attrs: [el.getAttribute('aria-label'), el.getAttribute('title'), el.getAttribute('data-testid'), el.getAttribute('data-guide-id'), c.getAttribute('data-testid'), c.getAttribute('data-guide-id'), c.getAttribute('aria-label')].filter(Boolean).join(' '), text: (c.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 80), tag: el.tagName, isSelect: !!el.closest('.q-select, select'), isInput: !!el.closest('input, textarea, .q-field') };
}

function DIAG (sels) {
  return sels.map(q => { let all = []; try { all = Array.prototype.slice.call(document.querySelectorAll(q)); } catch (e) { return q + ' → некоректний селектор'; }
    const vis = all.filter(e => { const r = e.getBoundingClientRect(); const cs = getComputedStyle(e); return (r.width || r.height) && cs.visibility !== 'hidden' && cs.display !== 'none' && cs.opacity !== '0'; }).length;
    return q + ' → у DOM ' + all.length + ', видимих ' + vis; });
}

function CLICK_BTN (idx) {
  const rt = document.getElementById('medlink-guide-host').shadowRoot;
  const b = rt.querySelectorAll('.tip .ft button')[idx];
  if (b && !b.disabled) { b.click(); return true; }
  return false;
}

async function runScenario (browser, sc, scId, mode, role, meta) {
  const t0 = Date.now();
  const ctx = await browser.newContext({ viewport: { width: VW, height: VH }, locale: 'uk-UA', acceptDownloads: false });
  const empId = ROLE_IDS[role];
  await ctx.addInitScript(id => { try { localStorage.setItem('medlink.lis.employeeId', id); } catch (e) { } }, empId);
  const reports = {};
  const writes = [];
  if (!A['allow-writes']) {
    await ctx.route(/\/api\/v1\/(?!guide\/)[^?]*(\?.*)?$/, route => {
      const m = route.request().method();
      if (m === 'GET' || m === 'HEAD' || m === 'OPTIONS') return route.fallback();
      writes.push(m + ' ' + route.request().url().replace(/^https?:\/\/[^/]+/, '').slice(0, 90));
      return route.fulfill({ status: 200, contentType: 'application/json', body: '{}' });
    });
  }
  await ctx.route(/\/api\/v1\/guide\/(anchor-reports|progress)(\?.*)?$/, route => {
    const req = route.request();
    if (req.method() === 'POST') {
      try { const b = JSON.parse(req.postData() || '{}'); if (b.stepId) reports[b.stepId] = { outcome: b.outcome, how: b.how, confidence: b.confidence }; } catch (e) { }
      return route.fulfill({ status: 200, contentType: 'application/json', body: 'null' });
    }
    return route.continue();
  });
  if (Object.keys(VARS).length) {
    await ctx.route(/\/api\/v1\/guide\/scenarios\/[^/]+\/play(\?.*)?$/, async route => {
      try {
        const resp = await route.fetch();
        const j = await resp.json();
        (j.variables || []).forEach(v => { if (v.name in VARS) v.defaultValue = VARS[v.name]; });
        return route.fulfill({ response: resp, json: j });
      } catch (e) { return route.fallback(); }
    });
  }
  const page = await ctx.newPage();
  page.on('dialog', d => d.dismiss().catch(() => {}));
  ctx.on('page', p => { if (p !== page) p.close().catch(() => {}); });
  let buf = { con: [], http: [] };
  page.on('console', m => { if (m.type() === 'error') { const t = m.text(); if (!/favicon|ResizeObserver|Failed to load resource/i.test(t)) buf.con.push(t.slice(0, 160)); } });
  page.on('pageerror', e => buf.con.push(('pageerror: ' + e.message).slice(0, 160)));
  page.on('response', r => { const s = r.status(); if (s >= 400 && r.url().startsWith(BASE.replace(/\/lab\/$/, ''))) buf.http.push(s + ' ' + r.request().method() + ' ' + r.url().replace(BASE.replace(/\/lab\/$/, ''), '').slice(0, 110)); });
  page.on('requestfailed', r => { const f = (r.failure() || {}).errorText || ''; if (!/ABORTED/i.test(f) && r.url().startsWith(BASE.replace(/\/lab\/$/, ''))) buf.http.push('FAIL ' + f + ' ' + r.url().replace(BASE.replace(/\/lab\/$/, ''), '').slice(0, 100)); });

  const rec = { code: sc.code, caption: sc.caption, folder: sc.folder, file: sc.file, role, mode, steps: [], total: sc.nSteps, completed: false, aborted: null, loadError: null, ms: 0, unsafeSkipped: 0 };
  let frozen = 0;
  const snap = async () => { const r = await guard(page.evaluate(SNAP).catch(() => null), 8000, 'TIMEOUT'); if (r === 'TIMEOUT') { frozen++; return null; } frozen = 0; return r; };
  const ev = (fn, arg, fb = null) => guard(page.evaluate(fn, arg).catch(() => fb), 8000, fb);
  let shots = 0;
  try {
    await page.goto(BASE, { waitUntil: 'domcontentloaded', timeout: 60000 });
    await page.waitForFunction(() => window.MedLinkGuide && window.MedLinkGuide.instance, null, { timeout: 60000 });
    await sleep(600);
    await guard(page.evaluate(id => window.MedLinkGuide.instance.start(id, { mode: 'guided' }), scId), 20000);
  } catch (e) {
    rec.loadError = String(e.message).slice(0, 200); rec.ms = Date.now() - t0; await guard(ctx.close().catch(() => {}), 10000); return rec;
  }

  let afterUnsafe = false; let expected = 0; let consecTimeouts = 0; let lastActionAt = Date.now();
  const add = (o) => { rec.steps.push(o); };
  const fillSkipped = (from, to) => {
    for (let k = from; k < to; k++) {
      const m = meta[k] || {};
      const opt = !!m.optional && !!m.anchor;
      add({ i: k, sid: m.id, anchor: m.anchor && m.anchor.code, status: opt ? (afterUnsafe ? 'blocked' : 'optional-missing') : 'auto', title: m.title, notes: [opt ? 'необов’язковий крок: елемент не знайдено, плеєр його пропустив' : 'пройдено плеєром без показу (' + (m.stepType || 'navigate/wait') + ')'], waitMs: 0 });
    }
  };
  for (let iter = 0; iter < sc.nSteps * 3 + 10; iter++) {
    let s = null; let settled = false;
    const tw = Date.now();
    let backSince = 0; let loopAt = -1;
    let allow = STEP_TIMEOUT;
    for (let k = expected; k < sc.nSteps && meta[k] && (meta[k].optional || /^(navigate|wait)$/.test(meta[k].stepType)); k++) allow += meta[k].stepType === 'wait' ? 10000 : 16000;
    allow = Math.min(allow, STEP_TIMEOUT + 60000);
    while (Date.now() - tw < allow) {
      s = await snap();
      if (frozen >= 3) break;
      if (!s) { await sleep(150); continue; }
      if (s.tip && s.tip.title === 'Готово!') { settled = true; break; }
      if (!s.run && !s.tip) { if (Date.now() - tw > 2500) { settled = true; break; } await sleep(150); continue; }
      if (s.tip && s.run && !WAITING.includes(s.tip.title)) {
        const m = /(\d+)\s*\/\s*(\d+)/.exec(s.tip.cnt || '');
        const shown = m ? +m[1] - 1 : s.run.i;
        if (shown >= expected && s.run.i >= expected) { settled = true; break; }
        if (shown < expected) { if (!backSince) backSince = Date.now(); else if (Date.now() - backSince > 5000) { loopAt = shown; break; } } else backSince = 0;
      }
      await sleep(150);
    }
    const waitMs = Date.now() - lastActionAt;
    if (loopAt >= 0) {
      const prev = rec.steps.filter(x => x.i === loopAt && x.status === 'ok').pop();
      const note = 'плеєр повернувся на крок ' + (loopAt + 1) + ' (цикл): дія не привела до очікуваного екрана/елемента';
      if (prev) { prev.status = 'noadvance'; prev.notes.push(note); if (!prev.shot) prev.shot = await shot(page, rec, loopAt); } else add({ i: loopAt, status: 'noadvance', title: '', notes: [note], waitMs });
      rec.aborted = 'цикл на кроці ' + (loopAt + 1); break;
    }
    if (frozen >= 3) { add({ i: expected, status: 'timeout', waitMs, title: '', notes: ['сторінка не відповідає (завислий JS >24 с)'], con: buf.con, http: buf.http }); rec.aborted = 'сторінка не відповідає на кроці ' + (expected + 1); break; }
    if (s && s.tip && s.tip.title === 'Готово!') { rec.completed = true; fillSkipped(expected, sc.nSteps); break; }
    if (!settled || !s || !s.run) {
      if (s && !s.run && expected >= sc.nSteps) { rec.completed = true; break; }
      if (!s || !s.run) { rec.aborted = 'плеєр зупинився на кроці ' + (expected + 1); break; }
      const stepInfo = { i: s && s.run ? s.run.i : expected, status: afterUnsafe ? 'blocked' : 'timeout', waitMs, title: s.tip ? s.tip.title : '', notes: ['зависання >' + STEP_TIMEOUT / 1000 + ' с: «' + (s.tip ? s.tip.title : '') + '»'], con: buf.con, http: buf.http };
      add(stepInfo); buf = { con: [], http: [] }; consecTimeouts++;
      if (shots < 1000) { stepInfo.shot = await shot(page, rec, expected); }
      if (consecTimeouts >= 2) { rec.aborted = 'два зависання поспіль на кроці ' + (expected + 1); break; }
      const skipIdx = s.tip ? s.tip.btns.findIndex(b => /Пропустити|Далі|Завершити/.test(b.t)) : -1;
      if (skipIdx >= 0) { await ev(CLICK_BTN, skipIdx); expected++; lastActionAt = Date.now(); continue; }
      rec.aborted = 'зависання на кроці ' + (expected + 1); break;
    }
    consecTimeouts = 0;
    const shownIdx = (() => { const m = /(\d+)\s*\/\s*(\d+)/.exec(s.tip.cnt || ''); return m ? +m[1] - 1 : s.run.i; })();
    fillSkipped(expected, shownIdx);
    expected = shownIdx;
    if (s.run.hasAnchor && !s.hole && !s.tip.warn) { for (let k = 0; k < 4 && !s.hole; k++) { await sleep(150); s = (await snap()) || s; } }
    if (s.hole && (mode === 'step' || s.hole.x + s.hole.w < 0 || s.hole.x > s.vw || s.hole.y + s.hole.h < 0 || s.hole.y > s.vh)) {
      for (let k = 0; k < 8; k++) {
        await sleep(130);
        const q = await snap();
        if (!q || !q.hole) break;
        const d = Math.abs(q.hole.x - s.hole.x) + Math.abs(q.hole.y - s.hole.y) + Math.abs(q.hole.w - s.hole.w) + Math.abs(q.hole.h - s.hole.h);
        s = q.tip && q.run ? q : s;
        if (d < 1.5) break;
      }
    }
    const wr = writes.splice(0);
    const st = { writes: wr.length ? wr : undefined, i: shownIdx, sid: s.run.sid, anchor: meta[shownIdx] && meta[shownIdx].anchor && meta[shownIdx].anchor.code, status: 'ok', waitMs, title: s.tip.title, url: s.url, notes: [], con: buf.con, http: buf.http };
    buf = { con: [], http: [] };
    const rp = reports[s.run.sid]; if (rp) { st.how = rp.how; st.outcome = rp.outcome; st.conf = rp.confidence; }
    if (s.tip.warn || /Не вдалося показати/.test(s.tip.title)) {
      st.status = /Не вдалося показати цей крок$/.test(s.tip.title) ? 'error' : (afterUnsafe ? 'blocked' : 'missing');
      st.notes.push((s.tip.warn || s.tip.title).slice(0, 200));
    } else if (s.run.hasAnchor) {
      if (s.run.highlight !== 'none') {
        if (!s.hole) { st.notes.push('нема підсвітки (hole)'); st.noHighlight = true; }
        else if (s.hole.x + s.hole.w < 0 || s.hole.y + s.hole.h < 0 || s.hole.x > s.vw || s.hole.y > s.vh) { st.notes.push('підсвітка поза екраном'); st.noHighlight = true; }
      }
      if (st.outcome === 'healed') st.notes.push('знайдено нечітким збігом (healed)');
    }
    if (st.status === 'missing' || st.status === 'blocked') {
      const strs = ((meta[shownIdx] || {}).anchor || {}).strategies || [];
      st.diag = await ev(DIAG, strs.filter(x => x.type !== 'reveal' && x.type !== 'text').map(x => x.value), null);
    }
    if (st.status !== 'ok' && shots < 1000) st.shot = await shot(page, rec, shownIdx);

    const btns = s.tip.btns;
    const idxNext = btns.findIndex(b => /^(Далі|Завершити|Пропустити крок)/.test(b.t));
    const idxAuto = btns.findIndex(b => /Зроби за мене/.test(b.t));
    const moveOn = async () => { const ok = idxNext >= 0 ? await ev(CLICK_BTN, idxNext, false) : false; if (!ok && idxNext >= 0) { await sleep(500); await ev(CLICK_BTN, idxNext); } };
    let unsafe = false; let under = null; let center = null;
    if (s.hole) center = { x: s.hole.x + s.hole.w / 2, y: s.hole.y + s.hole.h / 2 };
    if (center) under = await ev(UNDER, center);
    const clickLike = idxAuto >= 0 || (s.tip.hint || '').length > 0;
    if (!A['allow-writes'] && clickLike && st.status === 'ok') {
      const mm = meta[shownIdx] || {};
      const txt = ((mm.anchor && mm.anchor.caption) || '') + ' | ' + (under ? under.text + ' ' + under.attrs : '');
      if (DANGER.test(txt)) unsafe = true;
    }
    const before = shownIdx;
    let advanced = false;
    if (!unsafe && st.status === 'ok' && under && under.disabled && clickLike) {
      st.status = 'data-disabled'; st.notes.push('елемент вимкнений для цих даних («' + under.text.slice(0, 50) + '»): дію не виконано');
      afterUnsafe = true;
      await moveOn();
    } else if (unsafe) {
      afterUnsafe = true;
      st.status = 'unsafe'; st.notes.push('пропущено: небезпечно («' + (under ? under.text : st.title).slice(0, 60) + '»); якір перевірено'); rec.unsafeSkipped++;
      await moveOn();
    } else if (st.status !== 'ok') {
      await moveOn();
    } else if (mode === 'auto') {
      if (idxAuto >= 0) {
        await ev(CLICK_BTN, idxAuto);
        const mm2 = meta[shownIdx] || {};
        if (mm2.stepType === 'input' && /Enter/.test((mm2.body || '') + ' ' + (mm2.title || ''))) { await sleep(120); await guard(page.keyboard.press('Enter').catch(() => {}), 5000); }
      } else await moveOn();
    } else {
      const hint = s.tip.hint || '';
      const ok = await guard(userAction(page, s, hint, center, under, st).catch(() => false), 20000, false);
      if (!ok || !hint) { if (ok) await sleep(250); await moveOn(); }
    }
    if (st.status === 'ok') afterUnsafe = false;
    lastActionAt = Date.now();
    if (!unsafe && st.status === 'ok') {
      const ta = Date.now();
      while (Date.now() - ta < 6000) {
        const q = await snap();
        if (frozen >= 3) break;
        if (!q) { await sleep(120); continue; }
        if (!q.run && !(q.tip && q.tip.title !== 'Готово!')) { advanced = true; break; }
        const m = q.tip && /(\d+)\s*\/\s*(\d+)/.exec(q.tip.cnt || '');
        if ((q.run && q.run.i !== before) || (m && +m[1] - 1 !== before) || (q.tip && q.tip.title === 'Готово!')) { advanced = true; break; }
        await sleep(120);
      }
      if (!advanced) {
        st.status = 'noadvance'; st.notes.push('дія не просунула крок за 6 с (' + (mode === 'auto' ? 'Зроби за мене' : 'клік/введення користувача') + ')');
        if (shots < 1000) st.shot = await shot(page, rec, shownIdx);
        await moveOn();
      }
    }
    add(st);
    expected = before + 1;
    if (expected >= sc.nSteps) {
      const tf = Date.now();
      while (Date.now() - tf < 4000) { const q = await snap(); if (!q || (q.tip && q.tip.title === 'Готово!') || (!q.run && !q.tip)) { rec.completed = true; break; } await sleep(150); }
      if (!rec.completed) { const q = await snap(); if (q && q.run && q.tip && !WAITING.includes(q.tip.title)) { } else rec.completed = true; }
      if (rec.completed) { fillSkipped(expected, sc.nSteps); break; }
    }
  }
  rec.ms = Date.now() - t0;
  if (frozen >= 3) rec.frozen = true;
  await guard(ctx.close().catch(() => {}), 10000);
  return rec;
}

async function shot (page, rec, i) {
  try {
    const dir = path.join(OUT, 'shots'); fs.mkdirSync(dir, { recursive: true });
    const fn = (rec.code + '_' + rec.mode + '_' + (i + 1)).replace(/[^\w.-]/g, '_') + '.jpg';
    await page.screenshot({ path: path.join(dir, fn), type: 'jpeg', quality: 35, timeout: 8000 });
    return 'shots/' + fn;
  } catch (e) { return null; }
}

async function userAction (page, s, hint, c, under, st) {
  if (!c) return false;
  const stepVal = await page.evaluate(() => { const r = window.MedLinkGuide.instance.player.run; const x = r.scenario.steps[r.i]; return { text: (x.body || '') + ' ' + (x.title || ''), type: x.stepType, expect: x.expect, mode: x.inputMode, value: x.inputValue || '', vars: r.vars }; }).catch(() => null);
  if (!stepVal) return false;
  const { type, expect: ex } = stepVal;
  let value = stepVal.value || '';
  value = value.replace(/\{\{\s*([\w.]+)\s*\}\}/g, (m, k) => (stepVal.vars && stepVal.vars[k] !== undefined ? stepVal.vars[k] : ''));
  try {
    if (type === 'input' || ex === 'input') {
      if (stepVal.mode === 'prefill' && value) return false;
      await page.mouse.click(c.x, c.y);
      await page.keyboard.press('Control+A').catch(() => {});
      if (value) await page.keyboard.type(String(value), { delay: 5 }); else await page.keyboard.type('тест', { delay: 5 });
      if (/Enter/.test(stepVal.text || '')) await page.keyboard.press('Enter');
      return true;
    }
    if (type === 'select' || ex === 'change') {
      await page.mouse.click(c.x, c.y);
      await sleep(400);
      const item = value ? page.locator('.q-menu .q-item', { hasText: value }).first() : page.locator('.q-menu .q-item').first();
      if (await item.count()) { await item.click({ timeout: 3000 }); return true; }
      return true;
    }
    if (ex === 'click' || ex === 'route' || type === 'click' || type === 'hover') {
      await page.mouse.click(c.x, c.y);
      return true;
    }
  } catch (e) { st.notes.push('помилка емуляції: ' + String(e.message).slice(0, 100)); }
  return false;
}

function journalFile (mode) { return path.join(OUT, 'journal-' + mode + '.jsonl'); }
function readJournal (dir) {
  const out = [];
  if (!fs.existsSync(dir)) return out;
  for (const f of fs.readdirSync(dir).filter(x => /^journal-.*\.jsonl$/.test(x))) {
    for (const line of fs.readFileSync(path.join(dir, f), 'utf8').split('\n')) { if (line.trim()) { try { out.push(JSON.parse(line)); } catch (e) { } } }
  }
  const last = new Map(); for (const r of out) last.set(r.mode + '|' + r.code, r);
  return [...last.values()];
}
const FAIL = new Set(['missing', 'error', 'timeout', 'noadvance']);
const WARN = new Set(['blocked', 'optional-missing', 'data-disabled']);
function summarize (recs) {
  const S = {};
  for (const mode of ['auto', 'step']) {
    const rs = recs.filter(r => r.mode === mode);
    if (!rs.length) continue;
    const m = { scenarios: rs.length, completed: 0, failedScenarios: 0, steps: 0, ok: 0, auto: 0, unsafe: 0, fail: {}, blocked: 0, optMissing: 0, dataDisabled: 0, warn: { noHighlight: 0, healed: 0, console: 0, http: 0 }, ms: 0, loadErrors: 0, aborted: 0, perFailure: [] };
    for (const r of rs) {
      m.ms += r.ms; if (r.completed) m.completed++; if (r.loadError) m.loadErrors++; if (r.aborted) m.aborted++;
      let bad = !!r.loadError || !!r.aborted;
      for (const s of r.steps) {
        m.steps++;
        if (s.status === 'ok') m.ok++; else if (s.status === 'auto') m.auto++; else if (s.status === 'unsafe') m.unsafe++;
        else if (s.status === 'blocked') m.blocked++;
        else if (s.status === 'data-disabled') m.dataDisabled++;
        else if (s.status === 'optional-missing') m.optMissing++;
        else if (FAIL.has(s.status)) { m.fail[s.status] = (m.fail[s.status] || 0) + 1; bad = true; m.perFailure.push({ code: r.code, i: s.i + 1, status: s.status, title: s.title, note: (s.notes || [])[0] || '' }); }
        if (s.noHighlight) m.warn.noHighlight++;
        if (s.outcome === 'healed') m.warn.healed++;
        if (s.con && s.con.length) m.warn.console++;
        if (s.http && s.http.length) m.warn.http++;
      }
      if (bad) m.failedScenarios++;
    }
    S[mode] = m;
  }
  return S;
}
function writeCsv (recs, dir) {
  const q = v => '"' + String(v === undefined || v === null ? '' : v).replace(/"/g, '""') + '"';
  const lines = ['scenario;mode;role;step;status;how;outcome;waitMs;title;notes;console;http;shot'];
  for (const r of recs) for (const s of r.steps) lines.push([r.code, r.mode, r.role, s.i + 1, s.status, s.how, s.outcome, s.waitMs, s.title, (s.notes || []).join(' / '), (s.con || []).join(' / '), (s.http || []).join(' / '), s.shot].map(q).join(';'));
  fs.writeFileSync(path.join(dir, 'steps.csv'), '﻿' + lines.join('\n'), 'utf8');
}
function fmtMs (ms) { const m = Math.round(ms / 60000); return m >= 60 ? Math.floor(m / 60) + ' год ' + (m % 60) + ' хв' : m + ' хв'; }
function writeSummary (dir, recs, writeDoc) {
  const S = summarize(recs);
  fs.writeFileSync(path.join(dir, 'summary.json'), JSON.stringify(S, null, 1));
  writeCsv(recs, dir);
  if (!writeDoc) return S;
  const L = ['# Звіт наскрізної перевірки інтерактивних інструкцій', '', `Дата прогону: ${path.basename(dir)}. Стенд: ${BASE}. Інструмент: \`tools/guide/guide_e2e.mjs\` (headless Chromium, справжній плеєр).`, '',
    'Режими: **auto** — кнопка «Зроби за мене»; **step** — емуляція користувача (клік по підсвіченій зоні, введення, вибір). Кроки, що пишуть дані (зберегти, верифікувати, видати, скасувати, відправити, видалити, підписати…), не виконуються — статус «небезпечно», але якір перевіряється.', ''];
  for (const mode of Object.keys(S)) {
    const m = S[mode];
    L.push(`## Режим ${mode}`, '', `- Сценаріїв: ${m.scenarios}, дійшли до кінця: ${m.completed}, зі збоями: ${m.failedScenarios} (не завантажились: ${m.loadErrors}, перервано: ${m.aborted})`,
      `- Кроків: ${m.steps}; пройдено: ${m.ok}; без показу (navigate/wait/необов’язкові): ${m.auto}; пропущено як небезпечні: ${m.unsafe}; не перевірено через пропущений запис (blocked): ${m.blocked}; необов’язкові не знайдено: ${m.optMissing}; елемент вимкнений даними: ${m.dataDisabled}`,
      `- Збійні кроки: ${Object.keys(m.fail).map(k => k + ' ' + m.fail[k]).join(', ') || 'немає'}`,
      `- Зауваження: без підсвітки ${m.warn.noHighlight}, нечіткий збіг ${m.warn.healed}, помилки консолі ${m.warn.console}, мережа 4xx/5xx ${m.warn.http}`,
      `- Час прогону: ${fmtMs(m.ms)}`, '');
    if (m.perFailure.length) {
      L.push('| Інструкція | Крок | Статус | Назва кроку | Причина |', '|---|---|---|---|---|');
      for (const f of m.perFailure.slice(0, 400)) L.push(`| ${f.code} | ${f.i} | ${f.status} | ${String(f.title).replace(/\|/g, '/')} | ${String(f.note).replace(/\|/g, '/').slice(0, 120)} |`);
      L.push('');
    }
  }
  fs.writeFileSync(path.join(root, 'docs', 'GUIDE_E2E_REPORT.md'), L.join('\n'));
  return S;
}

async function main () {
  if (A.summary) {
    const dir = path.resolve(root, String(A.summary));
    const S = writeSummary(dir, readJournal(dir), !!A['write-doc']);
    console.log(JSON.stringify(S, (k, v) => (k === 'perFailure' ? undefined : v), 1));
    return;
  }
  fs.mkdirSync(OUT, { recursive: true });
  let list = loadSeed();
  if (A.filter && A.filter !== true) { const f = String(A.filter).toLowerCase(); list = list.filter(s => s.code.toLowerCase().includes(f) || s.caption.toLowerCase().includes(f)); }
  if (A.folder && A.folder !== true) list = list.filter(s => s.folder === A.folder);
  if (A['failed-only'] && A['failed-only'] !== true) {
    const p = path.resolve(root, String(A['failed-only']));
    const src = fs.statSync(p).isFile() ? fs.readFileSync(p, 'utf8').split(String.fromCharCode(10)).filter(Boolean).map(l => JSON.parse(l)) : readJournal(p);
    const FS = A['rerun-skipped'] ? new Set([...FAIL, 'unsafe', 'blocked', 'data-disabled']) : FAIL;
    const bad = new Set(src.filter(r => r.loadError || r.aborted || r.steps.some(s => FS.has(s.status))).map(r => r.code));
    list = list.filter(s => bad.has(s.code));
  }
  if (A.shard && A.shard !== true) { const [i, n] = String(A.shard).split('/').map(Number); list = list.filter((s, k) => k % n === i - 1); }
  if (A.limit) list = list.slice(0, +A.limit);

  const done = new Set();
  if (A.resume) for (const r of readJournal(OUT)) done.add(r.mode + '|' + r.code);

  const adminHdr = { 'X-MedLink-Employee-Id': ROLE_IDS.LAB_ADMIN };
  const cat = await fetch(BASE.replace(/\/lab\/$/, '') + '/lab/api/v1/guide/apps/lab/catalog?role=&route=', { headers: adminHdr }).then(r => r.json());
  const ids = new Map(cat.scenarios.map(s => [s.code, s.id]));

  const { chromium } = require('playwright');
  let browser = await chromium.launch({ headless: !A.headed, executablePath: findChrome() });
  const T0 = Date.now();
  let n = 0; const total = list.length * MODES.length;
  try {
    for (const mode of MODES) {
      for (const sc of list) {
        n++;
        if (done.has(mode + '|' + sc.code)) continue;
        const id = ids.get(sc.code);
        let rec;
        if (!id) rec = { code: sc.code, caption: sc.caption, folder: sc.folder, file: sc.file, role: pickRole(sc), mode, steps: [], total: sc.nSteps, completed: false, loadError: 'сценарію немає на стенді (не розгорнуто Seed)', ms: 0 };
        else {
          if (browser.__dead) { browser = await chromium.launch({ headless: !A.headed, executablePath: findChrome() }); }
          const play = await fetch(BASE + 'api/v1/guide/scenarios/' + id + '/play').then(r => r.json()).catch(() => ({ steps: [] }));
          rec = await runScenario(browser, sc, id, mode, pickRole(sc), play.steps || []);
          if (rec.frozen) { await guard(browser.close().catch(() => {}), 10000); browser.__dead = true; }
        }
        fs.appendFileSync(journalFile(mode), JSON.stringify(rec) + '\n');
        const bad = rec.steps.filter(s => FAIL.has(s.status)).length;
        console.log(`[${n}/${total}] ${mode} ${sc.code} (${rec.role}) кроків ${rec.steps.length}/${sc.nSteps}, збійних ${bad}${rec.loadError ? ', помилка: ' + rec.loadError : ''}${rec.aborted ? ', перервано: ' + rec.aborted : ''}, ${Math.round(rec.ms / 1000)} с`);
      }
    }
  } finally {
    await guard(browser.close().catch(() => {}), 10000);
    const recs = readJournal(OUT);
    writeSummary(OUT, recs, !!A['write-doc']);
    console.log('Готово за ' + fmtMs(Date.now() - T0) + '. Вихід: ' + OUT);
  }
}

main().catch(e => { console.error(e); process.exit(2); });
