#!/usr/bin/env node
import path from 'path';
import { VueIndex, WEB_SRC } from './lib/vue-index.mjs';
import { anchorInFiles } from './lib/anchor-check.mjs';
import { loadBundles, saveBundle, buildAnchorRegistry } from './lib/seed.mjs';

const APPLY = process.argv.includes('--apply');
const ix = new VueIndex();
const bundles = loadBundles();
const log = { dupRemoved: [], routesSet: 0, waitRouteSet: [], relocated: [], unverified: [], legend: 0 };

{
  const owner = new Map();
  for (const b of bundles) for (const s of b.json.scenarios || []) owner.set(s.code, b.name);
  for (const b of bundles) {
    const keep = [];
    for (const s of b.json.scenarios || []) {
      if (owner.get(s.code) === b.name) keep.push(s);
      else log.dupRemoved.push(s.code + ' ← ' + b.name + ' (діє версія з ' + owner.get(s.code) + ')');
    }
    b.json.scenarios = keep;
  }
}

for (const b of bundles) {
  for (const s of b.json.scenarios || []) {
    for (const st of s.steps || []) {
      if (st.anchor && st.anchor.code === 'lab.ol.ord-legend') { st.anchor = { code: 'lab.ol.ord-row' }; log.legend++; }
    }
  }
}

const reg = buildAnchorRegistry(bundles);
const defOf = code => { const r = reg.get(code); return r && r.defs.length ? r.defs[r.defs.length - 1].anchor.strategies : null; };
const routeFiles = new Map();
const filesOf = route => { if (!routeFiles.has(route)) { const f = ix.filesForRoute(route); routeFiles.set(route, f ? f.map(x => ix.files.get(x)) : null); } return routeFiles.get(route); };
const allRecs = [...ix.files.values()];
const layoutRecs = ix.deps(path.normalize(path.join(WEB_SRC, 'layouts', 'baseLayout', 'BaseLayout.vue'))).map(x => ix.files.get(x));
const routePatterns = [...ix.routes.keys()];
const isClickLike = st => st && (st.stepType === 'click' || st.expect === 'click' || st.expect === 'route');

for (const b of bundles) {
  for (const sc of b.json.scenarios || []) {
    let cur = sc.startRoute || '';
    let prev = null;
    for (const st of sc.steps || []) {
      if (st.route) { cur = st.route; prev = st; continue; }
      if (prev && prev.waitRoute && (prev.expect === 'route' || prev.stepType === 'navigate')) cur = prev.waitRoute;
      const code = st.anchor && st.anchor.code;
      const strategies = code ? (defOf(code) || st.anchor.strategies) : null;
      if (strategies && cur) {
        const here = filesOf(cur);
        const ok = here && anchorInFiles(here, strategies).found;
        const inLayout = !ok && anchorInFiles(layoutRecs, strategies).found;
        if (!ok && !inLayout && isClickLike(prev) && prev.anchor) {
          const cands = routePatterns.filter(rt => { const f = filesOf(rt); return f && anchorInFiles(f, strategies).found; });
          const near = cands.filter(rt => rt.startsWith(cur.split('?')[0]) && rt !== cur.split('?')[0]);
          const pick = near.length === 1 ? near[0] : (cands.length === 1 ? cands[0] : null);
          if (pick) {
            log.relocated.push(sc.code + ' → ' + pick + ' (було ' + cur + ')');
            if (!prev.waitRoute && prev.stepType !== 'navigate') { prev.waitRoute = pick; log.waitRouteSet.push(sc.code); }
            cur = pick;
          } else if (!anchorInFiles(allRecs, strategies).found) log.unverified.push(sc.code + ' ' + code);
        } else if (!ok && !inLayout && !anchorInFiles(allRecs, strategies).found) log.unverified.push(sc.code + ' ' + code);
      }
      if (!st.anchor && isClickLike(prev) && st.stepType !== 'navigate' && prev.anchor) { prev = st; continue; }
      if (cur) { st.route = cur; log.routesSet++; }
      prev = st;
    }
  }
}

console.log(JSON.stringify({
  дублів_прибрано: log.dupRemoved.length, route_виставлено: log.routesSet, waitRoute_додано: log.waitRouteSet.length,
  перенесено_на_інший_екран: log.relocated.length, не_підтверджено_в_коді: log.unverified.length, легенда: log.legend
}));
for (const l of log.dupRemoved) console.log('  дубль:', l);
for (const l of new Set(log.relocated)) console.log('  екран:', l);
for (const l of new Set(log.unverified)) console.log('  без підтвердження:', l);
if (APPLY) { for (const b of bundles) saveBundle(b); console.log('Seed записано'); }
