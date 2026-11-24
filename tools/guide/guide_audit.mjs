#!/usr/bin/env node
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';
import { VueIndex } from './lib/vue-index.mjs';
import { anchorInFiles } from './lib/anchor-check.mjs';
import { loadBundles, buildAnchorRegistry, iterSteps, anchorStrength } from './lib/seed.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const BASELINE = path.join(here, 'audit-baseline.json');

export function runAudit () {
  const ix = new VueIndex();
  const bundles = loadBundles();
  const allRecs = [...ix.files.values()];
  const reg = buildAnchorRegistry(bundles);
  const baseline = fs.existsSync(BASELINE) ? JSON.parse(fs.readFileSync(BASELINE, 'utf8').replace(/^﻿/, '')) : { weakAnchors: {} };
  const allowed = baseline.weakAnchors || {};
  const violations = [];
  const add = (kind, where, msg) => violations.push({ kind, where, msg });

  const seen = new Map();
  for (const b of bundles) for (const s of b.json.scenarios || []) {
    if (seen.has(s.code)) add('DUP_SCENARIO', b.name, 'код «' + s.code + '» вже є у ' + seen.get(s.code));
    else seen.set(s.code, b.name);
  }

  const defStrategies = code => { const r = reg.get(code); return r && r.defs.length ? r.defs[r.defs.length - 1].anchor.strategies : null; };
  let stepsTotal = 0; let stepsAnchored = 0;
  for (const it of iterSteps(bundles)) {
    stepsTotal++;
    const a = it.step.anchor; if (!a) continue;
    stepsAnchored++;
    const where = it.bundle.name + ' › ' + it.scenario.code + ' › крок ' + (it.index + 1);
    const strategies = (a.strategies && a.strategies.length) ? a.strategies : (a.code ? defStrategies(a.code) : null);
    if (!strategies || !strategies.some(s => s.type !== 'reveal')) add('NO_STRATEGY', where, 'якір «' + (a.code || '?') + '» без стратегій');
    if (!it.route) add('NO_ROUTE', where, 'крок з якорем «' + (a.code || '?') + '» без маршруту (додайте route у крок або startRoute в інструкцію)');
  }

  const idsInCode = new Set();
  for (const rec of allRecs) {
    for (const n of rec.nodes || []) {
      const v = n.attrs && (n.attrs['data-guide-id'] || n.attrs[':data-guide-id']);
      if (v) idsInCode.add(v);
    }
  }
  const dynPrefixes = new Set();
  for (const rec of allRecs) {
    for (const n of rec.nodes || []) {
      for (const k of Object.keys(n.attrs || {})) {
        if (!/^(:|v-bind:)data-(testid|guide-id)$/.test(k)) continue;
        for (const m of String(n.attrs[k]).matchAll(/'([^']{2,})'\s*\+|`([^`$]{2,})\$\{/g)) dynPrefixes.add(m[1] || m[2]);
      }
    }
  }
  const ATTR = /\[data-(?:testid|guide-id)\s*(?:=|\^=)\s*"([^"]+)"\]/;
  const coveredDyn = s => { const m = String(s.value).match(ATTR); return !!m && [...dynPrefixes].some(p => m[1].startsWith(p)); };
  const rootOf = s => { const m = String(s.value).trim().match(/^(\[data-(?:testid|guide-id)="[^"]+"\])(?:\s+.+|\.[\w-]+.*)$/); return m ? { type: s.type === 'guide' ? 'guide' : 'css', value: m[1] } : null; };
  const present = st => anchorInFiles(allRecs, st).found
    || st.some(coveredDyn)
    || st.some(s => { const r = rootOf(s); return r && (anchorInFiles(allRecs, [r]).found || coveredDyn(r)); });
  const weakNow = new Set();
  let strong = 0; let weak = 0; let withReveal = 0;
  for (const [code, r] of reg) {
    const defs = r.defs.length ? r.defs : [];
    for (const d of defs) {
      const st = d.anchor.strategies;
      const where = d.bundle.name + ' › ' + d.scenario.code + ' › якір ' + code;
      const real = st.filter(s => s.type !== 'reveal');
      if (!present(real) && !(code in allowed)) add('ORPHAN', where, 'жодна стратегія не знаходиться в шаблонах: ' + real.map(s => s.type + ':' + s.value).join(' | '));
      for (const s of real) {
        if (s.type !== 'guide') continue;
        const m = String(s.value).match(/data-guide-id="([^"]+)"/);
        if (m && !m[1].includes('$') && !idsInCode.has(m[1]) && !present([s])) add('ORPHAN_GUIDE', where, 'data-guide-id="' + m[1] + '" немає в шаблонах');
      }
      for (const s of st.filter(x => x.type === 'reveal')) {
        if (!present([{ type: 'css', value: s.value }])) add('ORPHAN_REVEAL', where, 'reveal «' + s.value + '» немає в шаблонах');
      }
      if (st.some(s => s.type === 'reveal')) withReveal++;
    }
    if (!defs.length) continue;
    const last = defs[defs.length - 1].anchor.strategies;
    if (anchorStrength(last) === 'strong') strong++; else { weak++; weakNow.add(code); }
  }
  for (const code of weakNow) {
    if (!(code in allowed)) {
      const r = reg.get(code);
      add('WEAK', code, 'якір без стійкої стратегії (' + r.steps.length + ' кр.). Додайте data-guide-id у шаблон і стратегію guide у Seed або внесіть виняток із причиною в audit-baseline.json');
    }
  }
  for (const code of Object.keys(allowed)) {
    if (!weakNow.has(code)) add('BASELINE_STALE', code, 'виняток у audit-baseline.json більше не потрібен (якір стійкий або зник) — приберіть запис');
  }

  return { violations, stats: { scenarios: seen.size, steps: stepsTotal, stepsAnchored, anchors: strong + weak, strong, weak, withReveal, allowedWeak: Object.keys(allowed).length } };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const { violations, stats } = runAudit();
  if (process.argv.includes('--json')) console.log(JSON.stringify({ stats, violations }, null, 2));
  else {
    for (const v of violations) console.log('[' + v.kind + '] ' + v.where + ' — ' + v.msg);
    if (process.argv.includes('--stats') || !violations.length) console.log('Статистика:', JSON.stringify(stats));
    console.log(violations.length ? 'ПОРУШЕНЬ: ' + violations.length : 'Аудит якорів інструкцій: порушень немає');
  }
  process.exit(violations.length ? 1 : 0);
}
