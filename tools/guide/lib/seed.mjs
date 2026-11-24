import fs from 'fs';
import path from 'path';
import { SEED_DIR } from './vue-index.mjs';

export function loadBundles () {
  const out = [];
  for (const f of fs.readdirSync(SEED_DIR).filter(x => x.endsWith('.json')).sort()) {
    const p = path.join(SEED_DIR, f);
    const raw = fs.readFileSync(p, 'utf8');
    const bom = raw.charCodeAt(0) === 0xFEFF;
    const body = bom ? raw.slice(1) : raw;
    out.push({ name: f, path: p, bom, endsWithNewline: /\n$/.test(body), crlf: body.includes('\r\n'), json: JSON.parse(body) });
  }
  return out;
}

export function saveBundle (b) {
  let s = JSON.stringify(b.json, null, 2);
  if (b.crlf) s = s.replace(/\n/g, '\r\n');
  if (b.endsWithNewline) s += b.crlf ? '\r\n' : '\n';
  fs.writeFileSync(b.path, (b.bom ? '﻿' : '') + s, 'utf8');
}

export function* iterSteps (bundles) {
  for (const b of bundles) {
    for (const sc of b.json.scenarios || []) {
      let cur = sc.startRoute || '';
      let prev = null;
      const steps = sc.steps || [];
      for (let i = 0; i < steps.length; i++) {
        const st = steps[i];
        if (st.route) cur = st.route;
        else if (prev && prev.waitRoute && (prev.expect === 'route' || prev.stepType === 'navigate')) cur = prev.waitRoute;
        yield { bundle: b, scenario: sc, step: st, index: i, route: cur, ownRoute: !!st.route, prev };
        prev = st;
      }
    }
  }
}

export function buildAnchorRegistry (bundles) {
  const reg = new Map();
  for (const it of iterSteps(bundles)) {
    const a = it.step.anchor;
    if (!a) continue;
    const code = a.code || null;
    if (!code) continue;
    let r = reg.get(code);
    if (!r) { r = { code, defs: [], refs: [], routes: new Set(), steps: [] }; reg.set(code, r); }
    if (a.strategies && a.strategies.length) r.defs.push({ anchor: a, bundle: it.bundle, scenario: it.scenario, index: it.index });
    else r.refs.push({ anchor: a, bundle: it.bundle, scenario: it.scenario, index: it.index });
    if (it.route) r.routes.add(it.route);
    r.steps.push(it);
  }
  return reg;
}

export const DYN_ID = /(\d{3,})|([0-9a-f]{8}-[0-9a-f]{4})/i;

export function simpleAttr (value) {
  const m = String(value).trim().match(/^[a-z]*\[(data-[a-z-]+)\s*([~|^$*]?=)\s*"([^"]+)"\]$/);
  return m ? { attr: m[1], op: m[2], val: m[3] } : null;
}

export function isStrongStrategy (s) {
  if (!s) return false;
  if (s.type === 'reveal') return false;
  const sa = simpleAttr(s.value);
  if (s.type === 'guide') return (!!sa && sa.op === '=') || /^\[data-guide-id="[^"]+"\](\s+.+)?$/.test(String(s.value).trim());
  if ((s.type === 'testid' || s.type === 'css') && sa) return sa.op === '=' && !DYN_ID.test(sa.val);
  if (s.type === 'id') return /^#[\w-]+$/.test(s.value) && !DYN_ID.test(s.value);
  return false;
}

export function anchorStrength (strategies) {
  const list = (strategies || []).filter(s => s.type !== 'reveal');
  if (!list.length) return 'none';
  if (list.some(isStrongStrategy)) return 'strong';
  return 'weak';
}

export function slug (s) {
  return String(s).toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
}
