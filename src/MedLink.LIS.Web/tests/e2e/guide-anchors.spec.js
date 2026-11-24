const { test, expect } = require('@playwright/test');
const fs = require('fs');
const path = require('path');

const ROUTES = [
  ['Замовлення', '/laboratory/orders', /Реєстрація направлень/],
  ['Прайс', '/laboratory/pricing', /Прайс|Платники|Ціни/i]
];

const NEED_DATA = /\btbody\b|\btr\b|\.q-table|\.q-checkbox|row/i;

const SEED_DIR = path.join(__dirname, '..', '..', '..', 'MedLink.Guide', 'Seed');

function anchorsForRoute (route) {
  const out = new Map();
  for (const f of fs.readdirSync(SEED_DIR).filter(x => x.endsWith('.json')).sort()) {
    const json = JSON.parse(fs.readFileSync(path.join(SEED_DIR, f), 'utf8').replace(/^﻿/, ''));
    const defs = new Map();
    for (const sc of json.scenarios || []) for (const st of sc.steps || []) {
      const a = st.anchor; if (a && a.code && a.strategies) defs.set(a.code, a.strategies);
    }
    for (const sc of json.scenarios || []) {
      let cur = sc.startRoute || ''; let prev = null;
      for (const st of sc.steps || []) {
        if (st.route) cur = st.route;
        else if (prev && prev.waitRoute && (prev.expect === 'route' || prev.stepType === 'navigate')) cur = prev.waitRoute;
        const a = st.anchor;
        if (a && a.code && cur.split('?')[0] === route && !out.has(a.code)) out.set(a.code, a.strategies || defs.get(a.code) || []);
        prev = st;
      }
    }
  }
  return out;
}

function selectorOf (strategies) {
  const order = ['guide', 'testid', 'id', 'css'];
  for (const t of order) {
    const s = strategies.find(x => x.type === t);
    if (s) return s.value;
  }
  return null;
}

const DANGER = /вийти|вихід|logout/i;

function seedScenarios () {
  const out = [];
  for (const f of fs.readdirSync(SEED_DIR).filter(x => x.endsWith('.json')).sort()) {
    const json = JSON.parse(fs.readFileSync(path.join(SEED_DIR, f), 'utf8').replace(/^﻿/, ''));
    const defs = new Map();
    for (const sc of json.scenarios || []) for (const st of sc.steps || []) {
      const a = st.anchor; if (a && a.code && a.strategies) defs.set(a.code, a.strategies);
    }
    for (const sc of json.scenarios || []) {
      const steps = (sc.steps || []).map(st => ({ ...st, strategies: st.anchor && st.anchor.code ? (st.anchor.strategies || defs.get(st.anchor.code) || []) : [] }));
      out.push({ code: sc.code, startRoute: sc.startRoute || '', variables: sc.variables || [], steps });
    }
  }
  return out;
}

function strategyLocator (page, s) {
  if (s.type === 'text') {
    const i = s.value.indexOf('|');
    return i > 0 ? page.locator(s.value.slice(0, i)).filter({ hasText: s.value.slice(i + 1) }) : page.getByText(s.value);
  }
  if (['guide', 'testid', 'id', 'css'].includes(s.type)) return page.locator(s.value);
  return null;
}

async function resolveAnchor (page, strategies, timeoutMs, reveal = true) {
  const first = selectorOf(strategies);
  const ordered = (first ? [page.locator(first)] : []).concat(strategies.filter(x => x.type !== 'reveal').map(x => strategyLocator(page, x)).filter(Boolean));
  const until = Date.now() + timeoutMs;
  let revealed = !reveal;
  while (true) {
    for (const loc of ordered) if (await loc.count().catch(() => 0)) return loc.first();
    if (!revealed) {
      revealed = true;
      for (const r of strategies.filter(x => x.type === 'reveal')) {
        const ctl = page.locator(r.value).first();
        if (await ctl.count()) { await ctl.click({ timeout: 5000 }).catch(() => {}); await page.waitForTimeout(400); }
      }
      continue;
    }
    if (Date.now() > until) return null;
    await page.waitForTimeout(250);
  }
}

function stepValue (sc, st) {
  const vars = Object.fromEntries(sc.variables.map(v => [v.name, v.defaultValue == null ? '' : String(v.defaultValue)]));
  return String(st.inputValue || '').replace(/\{\{\s*([\w.]+)\s*\}\}/g, (m, k) => (vars[k] !== undefined ? vars[k] : ''));
}

async function pickMenuItem (page, value) {
  const items = page.locator('.q-menu .q-item');
  if (value) await items.filter({ hasText: value }).first().waitFor({ state: 'visible', timeout: 5000 }).catch(() => {});
  try { await items.first().waitFor({ state: 'visible', timeout: 3000 }); } catch (e) { return; }
  const wanted = value ? items.filter({ hasText: value }) : items;
  await ((await wanted.count()) ? wanted : items).first().click({ timeout: 3000 }).catch(() => {});
  await expect(page.locator('.q-menu')).toHaveCount(0, { timeout: 3000 }).catch(() => {});
}

async function doStep (page, sc, st, el) {
  const type = st.stepType; const ex = st.expect;
  if (type === 'navigate') { if (st.route && !st.route.includes(':')) await page.goto(st.route); return; }
  if (!el) return;
  if (await el.isDisabled({ timeout: 5000 }).catch(() => false)) return;
  const text = ((await el.textContent({ timeout: 5000 }).catch(() => '')) || '') + ' ' + ((st.anchor && st.anchor.caption) || '');
  if (DANGER.test(text)) return;
  if (type === 'input' || ex === 'input') {
    const value = stepValue(sc, st) || 'тест';
    const tag = await el.evaluate(e => e.tagName, null, { timeout: 5000 }).catch(() => '');
    const input = /^(INPUT|TEXTAREA)$/.test(tag) ? el : el.locator('input, textarea').first();
    await input.click({ timeout: 5000 }).catch(() => {});
    await input.fill(value, { timeout: 5000 }).catch(() => {});
    if (/Enter/.test((st.body || '') + ' ' + (st.title || ''))) await input.press('Enter').catch(() => {});
    if (/списку/.test(st.body || '')) await pickMenuItem(page, '');
    return;
  }
  if (type === 'select' || ex === 'change') {
    await el.click({ timeout: 5000 }).catch(() => {});
    await pickMenuItem(page, stepValue(sc, st));
    return;
  }
  if (type === 'hover') { await el.hover({ timeout: 5000 }).catch(() => {}); return; }
  if (type === 'click' || ex === 'click' || ex === 'route') await el.click({ timeout: 5000 }).catch(() => {});
}

async function innerInput (loc) {
  const tag = await loc.evaluate(e => e.tagName, null, { timeout: 5000 }).catch(() => '');
  return /^(INPUT|TEXTAREA)$/.test(tag) ? loc : loc.locator('input, textarea').first();
}

async function openCreateDialog (page) {
  if (await page.locator('[data-testid="createOrderDialog"]').count()) return;
  await page.goto('/laboratory/orders');
  await page.waitForLoadState('networkidle', { timeout: 10000 }).catch(() => {});
  await page.locator('[data-testid="ordersCreate"]').first().click({ timeout: 10000 }).catch(() => {});
  await page.locator('[data-testid="createOrderDialog"]').waitFor({ state: 'visible', timeout: 10000 }).catch(() => {});
}

async function closeMenus (page) {
  if (await page.locator('.q-menu').count()) await page.keyboard.press('Escape').catch(() => {});
  await expect(page.locator('.q-menu')).toHaveCount(0, { timeout: 3000 }).catch(() => {});
}

const PREPARE = [
  [/ehealthNumber|referralInfo|orders-referral-counters/, async page => {
    await openCreateDialog(page);
    await closeMenus(page);
    await page.locator('[data-testid="referralType"] button').filter({ hasText: 'Е-направлення' }).first().click({ timeout: 5000 }).catch(() => {});
    const number = await innerInput(page.locator('[data-testid="ehealthNumber"]').first());
    await number.fill('0002-2026-B8M4', { timeout: 5000 }).catch(() => {});
    await number.press('Enter', { timeout: 5000 }).catch(() => {});
    await page.locator('[data-testid="referralInfo"]').waitFor({ state: 'visible', timeout: 10000 }).catch(() => {});
  }],
  [/orders-policy|orders-auth/, async page => {
    await openCreateDialog(page);
    await closeMenus(page);
    const search = await innerInput(page.locator('[data-guide-id="orders-cr-patient"]').first());
    await search.click({ timeout: 5000 }).catch(() => {});
    await search.fill('Коваленко', { timeout: 5000 }).catch(() => {});
    await pickMenuItem(page, 'Коваленко');
    await page.locator('[data-testid="payerSelect"]').first().click({ timeout: 5000 }).catch(() => {});
    await pickMenuItem(page, 'ІНГО — Базова');
  }],
  [/pricing-save/, async page => {
    const price = await innerInput(page.locator('[data-guide-id="pricing-price"]').first());
    const current = Number(String(await price.inputValue({ timeout: 5000 }).catch(() => '')).replace(',', '.')) || 0;
    await price.fill(String(current + 1), { timeout: 5000 }).catch(() => {});
    await price.press('Tab', { timeout: 5000 }).catch(() => {});
  }]
];

async function replayFor (page, codes) {
  const found = new Set();
  for (const sc of seedScenarios().filter(s => s.steps.some(st => st.anchor && codes.has(st.anchor.code)))) {
    if (sc.steps.every(st => !st.anchor || !codes.has(st.anchor.code) || found.has(st.anchor.code))) continue;
    await page.goto(sc.startRoute || '/');
    await page.waitForLoadState('networkidle', { timeout: 10000 }).catch(() => {});
    for (const st of sc.steps) {
      const want = st.anchor && codes.has(st.anchor.code);
      const prepare = want ? PREPARE.find(([re]) => re.test(st.strategies.map(x => x.value).join(' '))) : null;
      let el = st.strategies.length ? await resolveAnchor(page, st.strategies, want ? 8000 : 5000, !prepare) : null;
      if (want && !el && prepare) {
        await prepare[1](page);
        el = await resolveAnchor(page, st.strategies, 8000, false) || await resolveAnchor(page, st.strategies, 8000);
      }
      if (want && el) found.add(st.anchor.code);
      await doStep(page, sc, st, el);
      await page.waitForLoadState('networkidle', { timeout: 10000 }).catch(() => {});
      await page.waitForTimeout(300);
    }
  }
  return found;
}

for (const [name, route, heading] of ROUTES) {
  test(`якорі інструкцій екрана «${name}» знаходяться в DOM`, async ({ page }) => {
    test.setTimeout(15 * 60 * 1000);
    await page.goto(route);
    await page.waitForLoadState('networkidle');
    await expect(page.locator('body')).toContainText(heading);

    const missing = []; const needData = [];
    for (const [code, strategies] of anchorsForRoute(route)) {
      const sel = selectorOf(strategies);
      if (!sel) continue;
      let found = await page.locator(sel).count();
      if (!found) {
        for (const r of strategies.filter(x => x.type === 'reveal')) {
          const ctl = page.locator(r.value).first();
          if (await ctl.count()) { await ctl.click().catch(() => {}); await page.waitForTimeout(400); }
          found = await page.locator(sel).count();
          if (found) break;
        }
      }
      if (!found) (NEED_DATA.test(sel) ? needData : missing).push({ code, sel });
    }
    if (needData.length) console.log(`[guide-anchors] ${route}: потребують даних (${needData.length}):\n  ` + needData.map(x => `${x.code}  ${x.sel}`).join('\n  '));
    const replayed = missing.length ? await replayFor(page, new Set(missing.map(x => x.code))) : new Set();
    expect(missing.filter(x => !replayed.has(x.code)).map(x => `${x.code}  ${x.sel}`), `Якорі без елемента на ${route}`).toEqual([]);
  });
}
