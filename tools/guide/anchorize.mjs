#!/usr/bin/env node
import fs from 'fs';
import path from 'path';
import { VueIndex, attrStatic, WEB_SRC } from './lib/vue-index.mjs';
import { queryCss, queryText, queryIcon, renderedTags, serializeChain, tabConditions, findTab, expansionAncestors, parseSelector } from './lib/locator.mjs';
import { loadBundles, saveBundle, buildAnchorRegistry, anchorStrength, simpleAttr, slug } from './lib/seed.mjs';

const APPLY = process.argv.includes('--apply');
const REPORT = (process.argv.find(a => a.startsWith('--report=')) || '').slice(9);
const MAX_NODES = 6;

const SCREEN = {
  '/laboratory/orders': 'orders', '/laboratory/orders/:id': 'order', '/laboratory/pathology/cases/:id': 'pathcase', '/laboratory/refs': 'refs',
  '/laboratory/send-out': 'sendout', '/laboratory/pricing': 'pricing', '/laboratory/workstation': 'workstation', '/laboratory/quality-control': 'qc',
  '/laboratory/phlebotomy': 'phlebotomy', '/laboratory/dashboard': 'dashboard', '/laboratory/validation': 'validation', '/laboratory/microbiology': 'microbiology',
  '/laboratory/analytics-tat': 'tat', '/laboratory/pathology/intake': 'pathintake', '/laboratory/work': 'work', '/laboratory/norms': 'norms',
  '/laboratory/reports': 'reports', '/laboratory/ehealth': 'ehealth', '/laboratory/pathology/dictionaries': 'pathdict', '/laboratory/reagents': 'reagents',
  '/laboratory/dictionaries/tests': 'dicttests', '/laboratory/dictionaries': 'dicts', '/laboratory/dictionaries/organisms': 'dictorganisms',
  '/laboratory/clients': 'clients', '/laboratory/analyzers': 'analyzers', '/laboratory/analyzers/messages': 'anmessages', '/laboratory/analyzer-services': 'anservices',
  '/laboratory/samples/:barcode': 'sample', '/laboratory/logistics': 'logistics', '/laboratory/pathology/archive': 'patharchive', '/laboratory/admin/settings': 'settings',
  '/laboratory/order-matrix': 'ordermatrix', '/laboratory/sections': 'sections', '/laboratory/sections/journal': 'sectionjournal', '/laboratory/pathology': 'pathjournal',
  '/laboratory/cytology': 'cytojournal', '/laboratory/pathology/cito': 'pathcito', '/laboratory/biobank': 'biobank', '/laboratory/referrals': 'referrals',
  '/laboratory/notifications': 'notifications', '/laboratory/calibration': 'calibration', '/laboratory/import': 'import', '/laboratory/report-templates': 'reporttemplates',
  '/laboratory/microbiology/:id': 'culture', '/laboratory/admin/users': 'users', '/laboratory/audit': 'audit'
};
const screenOf = route => {
  const r = String(route || '').split('?')[0];
  return SCREEN[r] || slug(r.replace(/^\/laboratory\//, '').replace(/:/g, '')) || 'lab';
};

function stripScreenPrefix (tail, screen) {
  const parts = tail.split('-');
  if (parts.length < 2 || parts[0].length < 2) return tail;
  const p = parts[0];
  if (p[0] !== screen[0]) return tail;
  let i = 0;
  for (const ch of screen) if (ch === p[i]) i++;
  return i === p.length ? parts.slice(1).join('-') : tail;
}

function parseSelectorSafe (v) { try { return parseSelector(v); } catch (e) { return []; } }

const ix = new VueIndex();
const bundles = loadBundles();
const reg = buildAnchorRegistry(bundles);
const allFiles = [...ix.files.values()];

const inserts = new Map();
const nodeId = new Map();
const idNodes = new Map();
const key = n => n.file + ':' + n.start;

for (const rec of allFiles) {
  for (const n of rec.nodes) {
    const v = n.attrs['data-guide-id'];
    if (v) { nodeId.set(key(n), v); if (!idNodes.has(v)) idNodes.set(v, new Set()); idNodes.get(v).add(key(n)); }
  }
}

function claimId (wanted, nodes, altPrefix) {
  const ks = new Set(nodes.map(key));
  const tryId = id => { const o = idNodes.get(id); return !o || [...o].every(k => ks.has(k)); };
  let id = wanted;
  if (!tryId(id) && altPrefix) id = slug(altPrefix + '-' + wanted);
  for (let i = 2; !tryId(id); i++) id = wanted + '-' + i;
  return id;
}
function setId (n, id) {
  const k = key(n);
  if (nodeId.get(k) === id) return;
  nodeId.set(k, id);
  if (!idNodes.has(id)) idNodes.set(id, new Set());
  idNodes.get(id).add(k);
  if (!n.attrs['data-guide-id']) {
    if (!inserts.has(n.file)) inserts.set(n.file, []);
    inserts.get(n.file).push({ pos: n.startTagEnd, text: ' data-guide-id="' + id + '"' });
    n.attrs['data-guide-id'] = id;
  }
}

const VIRTUAL = new Set(['template', 'slot', 'component', 'transition', 'keep-alive', 'router-view', 'q-tab-panel-virtual']);

function locate (strategies, files, route) {
  const tried = [];
  for (const s of strategies) {
    if (s.type === 'reveal' || s.type === 'text' || s.type === 'aria') continue;
    if (/^[^\[.#:]*$/.test(s.value) && !s.value.includes(' ') && s.type !== 'css') continue;
    const nodes = queryCss(files, s.value);
    tried.push(s.type + ':' + s.value + '→' + (nodes ? nodes.length : 'ПОМИЛКА'));
    if (nodes && nodes.length) return { nodes, via: s.type, tried };
  }
  for (const s of strategies) {
    if (s.type !== 'text') continue;
    const i = s.value.indexOf('|');
    const tag = i >= 0 ? s.value.slice(0, i) : '';
    const text = i >= 0 ? s.value.slice(i + 1) : s.value;
    if (tag === 'i') {
      const nodes = queryIcon(files, text);
      tried.push('icon:' + text + '→' + nodes.length);
      if (nodes.length) return { nodes, via: 'icon', tried };
      continue;
    }
    let res = queryText(files, text, tag);
    let fz = 0;
    if (!res.length) { res = queryText(files, text, tag, 1).filter(o => { if (!tag) return true; const r = renderedTags(o.node, o.how); return r.includes(tag) || r.includes('*'); }); fz = res.length ? 1 : 0; }
    tried.push('text:' + text + '→' + res.length);
    if (res.length) return { nodes: res.map(r => r.node), via: 'text', tried, fuzzy: fz };
  }
  for (const s of strategies) {
    if (s.type !== 'aria') continue;
    let res = queryText(files, s.value, '');
    let fz = 0;
    if (!res.length) { res = queryText(files, s.value, '', 1); fz = res.length ? 1 : 0; }
    if (!res.length) { res = queryText(files, s.value, '', 2); fz = res.length === 1 ? 2 : 0; if (res.length !== 1) res = []; }
    tried.push('aria:' + s.value + '→' + res.length);
    if (res.length) return { nodes: res.map(r => r.node), via: 'aria', tried, fuzzy: fz };
  }
  for (const s of strategies) {
    if (s.type !== 'css' && s.type !== 'testid') continue;
    if (s.value.trim() === '.q-page') {
      const roots = files.flatMap(f => f.nodes.filter(n => !n.parent)).slice(0, 1);
      if (roots.length) return { nodes: roots, via: 'page-root', tried };
      continue;
    }
    const chain = parseSelectorSafe(s.value);
    for (let k = chain.length - 1; k >= 1; k--) {
      const nodes = queryCss(files, serializeChain(chain.slice(0, k)));
      if (nodes && nodes.length && nodes.length <= MAX_NODES) {
        return { nodes, via: 'rooted', rootRaw: chain[0].raw, rest: (chain[k].comb === '>' ? ' > ' : ' ') + serializeChain(chain.slice(k).map((c, i) => Object.assign({}, c, i === 0 ? { comb: ' ' } : {}))).trim(), tried };
      }
    }
  }
  return { nodes: [], via: null, tried };
}

const OVERRIDES = JSON.parse(fs.readFileSync(new URL('./anchor-overrides.json', import.meta.url), 'utf8'));

function openingTag (n) {
  const rec = ix.files.get(path.normalize(n.file));
  const s = rec.text; let q = null;
  for (let i = n.start; i < s.length; i++) {
    const ch = s[i];
    if (q) { if (ch === q) q = null; } else if (ch === '"' || ch === "'") q = ch; else if (ch === '>') return s.slice(n.start, i + 1);
  }
  return s.slice(n.start, n.start + 400);
}
function locateOverride (ov) {
  const rec = ix.files.get(path.normalize(path.join(WEB_SRC, ov.file)));
  if (!rec) return { nodes: [], via: null, tried: ['файл не знайдено ' + ov.file] };
  if (ov.contains) return { nodes: rec.nodes.filter(n => [...n.texts, ...n.interp].some(t => t.includes(ov.contains))), via: 'override', tried: ['contains ' + ov.contains] };
  return { nodes: rec.nodes.filter(n => openingTag(n).includes(ov.match)), via: 'override', tried: ['override ' + ov.match] };
}

const report = { patched: [], reveal: [], unresolved: [], skipped: 0, kept: [] };
const seedPatch = new Map();

function revealFor (nodes, screen) {
  const n = nodes[0];
  const rec = ix.files.get(path.normalize(n.file));
  const out = [];
  for (const c of tabConditions(n)) {
    const tab = findTab(rec, c.model, c.name);
    if (!tab) continue;
    let sel;
    const tid = attrStatic(tab, 'data-testid');
    const gid = tab.attrs['data-guide-id'];
    if (gid) sel = '[data-guide-id="' + gid + '"]';
    else if (tid && !/\$\{/.test(tid)) sel = '[data-testid="' + tid + '"]';
    else {
      const id = claimId(slug(screen + '-tab-' + c.name), [tab]);
      setId(tab, id);
      sel = '[data-guide-id="' + id + '"]';
    }
    out.push(sel);
  }
  for (const ex of expansionAncestors(n)) {
    const gid = ex.attrs['data-guide-id'] || (() => { const id = claimId(slug(screen + '-expansion-' + (attrStatic(ex, 'group') || 'item')), [ex]); setId(ex, id); return id; })();
    out.push('[data-guide-id="' + gid + '"].q-expansion-item--collapsed > .q-expansion-item__container > .q-item');
  }
  return out;
}

const jobs = [];
for (const r of reg.values()) {
  if (!r.defs.length) { report.unresolved.push({ code: r.code, why: 'немає визначення (strategies)' }); continue; }
  const def = r.defs[r.defs.length - 1].anchor;
  const strategies = def.strategies;
  const strength = anchorStrength(strategies);
  const routes = [...r.routes].filter(Boolean);
  let files = [];
  for (const rt of routes) { const f = ix.filesForRoute(rt); if (f) for (const x of f) if (!files.includes(x)) files.push(x); }
  const fileRecs = files.length ? files.map(f => ix.files.get(f)) : allFiles;
  const screen = screenOf(routes[0]);
  const ov = OVERRIDES[r.code];
  if (ov && ov.keep) { report.kept.push({ code: r.code, reason: ov.keep }); continue; }
  if (ov && ov.strategy) {
    seedPatch.set(r.code, { guide: [{ type: ov.strategy.type, value: ov.strategy.value }], reveal: [], text: ov.text || null });
    report.patched.push({ code: r.code, id: ov.strategy.value, nodes: 0, via: 'override-strategy', fuzzy: 0, caption: def.caption, old: '', at: '' });
    continue;
  }
  let loc = ov && ov.file ? locateOverride(ov) : locate(strategies, fileRecs, routes[0]);
  if (!ov && !loc.nodes.length && files.length) {
    const wide = locate(strategies, allFiles, routes[0]);
    if (wide.nodes.length && wide.nodes.length <= 2 && !wide.fuzzy) loc = wide;
  }
  loc.nodes = loc.nodes.filter((n, i, a) => a.indexOf(n) === i && !VIRTUAL.has(n.tag));
  if (loc.nodes.length > MAX_NODES && routes.length) {
    const pages = routes.map(rt => ix.pageForRoute(rt)).filter(Boolean);
    const own = loc.nodes.filter(n => pages.includes(path.normalize(n.file)));
    if (own.length && own.length <= MAX_NODES) loc.nodes = own;
  }
  jobs.push({ r, def, strategies, strength, routes, screen, ov, loc });
}

function specificity (j) {
  const v = j.loc.via;
  if (v === 'rooted' || v === 'page-root') return 3;
  if (v === 'css') {
    const s = j.strategies.find(x => x.type === 'css' || x.type === 'testid');
    const last = s ? s.value.trim().split(/\s+/).pop() : '';
    return /^[a-z.][\w.-]*(:[\w()-]+)?$/i.test(last) ? 2 : 1;
  }
  return 0;
}
jobs.sort((a, b) => specificity(a) - specificity(b));

for (const J of jobs) {
  const { r, def, strategies, strength, routes, screen, ov, loc } = J;
  if (specificity(J) >= 2 && loc.nodes.length > 1) {
    const free = loc.nodes.filter(n => !nodeId.get(key(n)));
    if (free.length) loc.nodes = free;
  }
  const patch = { guide: [], reveal: [], text: ov && ov.text ? ov.text : null };
  if (strength !== 'strong') {
    if (!loc.nodes.length) { report.unresolved.push({ code: r.code, routes, why: 'елемент не знайдено в шаблонах', tried: loc.tried, sel: strategies.map(s => s.type + ':' + s.value) }); continue; }
    if (loc.nodes.length > MAX_NODES) { report.unresolved.push({ code: r.code, routes, why: 'неоднозначно: ' + loc.nodes.length + ' кандидатів', files: [...new Set(loc.nodes.map(n => path.relative(WEB_SRC, n.file)))], sel: strategies.map(s => s.type + ':' + s.value) }); continue; }
    const existing = [...new Set(loc.nodes.map(n => nodeId.get(key(n))).filter(Boolean))];
    if (loc.via === 'rooted') {
      const rootName = slug(loc.rootRaw.replace(/^\[data-testid="(.*)"\]$/, '$1').replace(/([a-z0-9])([A-Z])/g, '$1-$2').replace(/^\./, ''));
      const idr = existing[0] || claimId(slug(rootName.startsWith(screen) ? rootName : screen + '-' + rootName), loc.nodes);
      for (const n of loc.nodes) setId(n, idr);
      patch.guide = ['[data-guide-id="' + idr + '"]' + loc.rest];
      report.patched.push({ code: r.code, id: idr, nodes: loc.nodes.length, via: 'rooted', fuzzy: 0, caption: def.caption, old: strategies.map(s => s.type + ':' + s.value).join(' ¦ ').slice(0, 90), at: '' });
      patch.reveal = revealFor(loc.nodes, screen);
      if (patch.reveal.length) report.reveal.push({ code: r.code, reveal: patch.reveal });
      seedPatch.set(r.code, patch);
      continue;
    }
    let tail = r.code.split('.').pop();
    tail = stripScreenPrefix(tail, screen);
    const mid = r.code.split('.').slice(-2, -1)[0] || '';
    let ids = existing;
    if (!ids.length) {
      const id = claimId(slug(screen + '-' + tail), loc.nodes, mid);
      ids = [id];
    }
    for (const n of loc.nodes) setId(n, ids[0]);
    patch.guide = ids.map(id => '[data-guide-id="' + id + '"]');
    report.patched.push({ code: r.code, id: ids[0], nodes: loc.nodes.length, via: loc.via, fuzzy: loc.fuzzy || 0, caption: def.caption, old: strategies.map(s => s.type + ':' + s.value).join(' ¦ ').slice(0, 90), at: loc.nodes.map(n => path.relative(WEB_SRC, n.file) + ' <' + n.tag + '>').join(', ').slice(0, 120) });
  } else {
    report.skipped++;
  }
  if (loc.nodes.length && loc.nodes.length <= MAX_NODES) {
    patch.reveal = revealFor(loc.nodes, screen);
    if (patch.reveal.length) report.reveal.push({ code: r.code, reveal: patch.reveal });
  }
  seedPatch.set(r.code, patch);
}

function applySeed () {
  let changed = 0;
  for (const r of reg.values()) {
    const p = seedPatch.get(r.code);
    if (!p || (!p.guide.length && !p.reveal.length && !p.text)) continue;
    for (const d of r.defs) {
      const a = d.anchor;
      const before = JSON.stringify(a.strategies);
      const gvals = p.guide.map(g => (typeof g === 'string' ? g : g.value));
      let list = a.strategies.filter(s => s.type !== 'reveal' && !gvals.includes(s.value));
      const guides = p.guide.map((value, i) => (typeof value === 'string' ? { type: 'guide', value, weight: 100 - i } : { type: value.type, value: value.value, weight: 100 - i }));
      list = list.map(s => (s.weight > 90 && s.type !== 'guide' ? Object.assign({}, s, { weight: 90 }) : s));
      if (p.text) list = list.filter(s => s.type !== 'text' && s.type !== 'aria').concat([{ type: 'text', value: p.text, weight: 60 }]);
      const reveals = p.reveal.map((value, i) => ({ type: 'reveal', value, weight: 50 - i }));
      a.strategies = [...guides, ...list, ...reveals];
      if (JSON.stringify(a.strategies) !== before) changed++;
    }
  }
  const touched = new Set();
  for (const r of reg.values()) for (const d of r.defs) touched.add(d.bundle);
  for (const b of touched) saveBundle(b);
  return changed;
}

function applyVue () {
  let n = 0;
  for (const [file, list] of inserts) {
    let text = fs.readFileSync(file, 'utf8');
    list.sort((a, b) => b.pos - a.pos);
    const seen = new Set();
    for (const ins of list) {
      const k = ins.pos + ins.text;
      if (seen.has(k)) continue;
      seen.add(k);
      text = text.slice(0, ins.pos) + ins.text + text.slice(ins.pos);
      n++;
    }
    fs.writeFileSync(file, text, 'utf8');
  }
  return n;
}

console.log(JSON.stringify({
  anchors: reg.size, patched: report.patched.length, strongSkipped: report.skipped, withReveal: report.reveal.length,
  unresolved: report.unresolved.length, insertsInVue: [...inserts.values()].reduce((s, l) => s + l.length, 0), files: inserts.size
}));
if (REPORT) fs.writeFileSync(REPORT, JSON.stringify(report, null, 1));
if (APPLY) {
  const v = applyVue(); const s = applySeed();
  console.log('Записано: вставок у .vue =', v, ', змінених якорів у Seed =', s);
}
