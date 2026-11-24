import { norm, attrStatic, hasClass } from './vue-index.mjs';

const LABEL_ATTRS = ['label', 'title', 'placeholder', 'hint', 'caption', 'aria-label'];

const LABEL_RENDER = { 'q-btn': ['span'], 'q-tab': ['span'], 'q-route-tab': ['span'], 'q-input': ['div'], 'q-select': ['div'], 'q-field': ['div'], 'q-toggle': ['div'], 'q-checkbox': ['div'], 'q-radio': ['div'], 'q-btn-dropdown': ['span'], 'q-expansion-item': ['div'], 'q-badge': ['div'], 'q-chip': ['div'], 'q-banner': ['div'], 'q-btn-toggle': ['span'], 'q-slider': ['div'] };
const TEXT_RENDER = { 'q-item-label': ['div'], 'q-badge': ['div'], 'q-chip': ['div'], 'q-banner': ['div'], 'q-btn': ['span'], 'q-tab': ['span'], 'q-card-section': ['div'], 'q-td': ['td'], 'q-th': ['th'], 'q-toolbar-title': ['div'], 'q-tooltip': ['div'], 'q-item-section': ['div'], 'q-card-actions': ['div'], 'q-icon': ['i'], 'router-link': ['a'], 'page-header': ['div'] };

export function parseSelector (sel) {
  const out = []; let pending = ' ';
  const tokens = sel.replace(/\s*>\s*/g, ' > ').trim().split(/\s+(?![^\[]*\])/);
  for (const t of tokens) {
    if (t === '>') { pending = '>'; continue; }
    out.push({ comb: pending, raw: t, comp: parseCompound(t) }); pending = ' ';
  }
  return out;
}

function parseCompound (raw) {
  const c = { tag: null, classes: [], attrs: [], pseudos: [] };
  let rest = raw;
  const tag = rest.match(/^[a-zA-Z][\w-]*/);
  if (tag) { c.tag = tag[0].toLowerCase(); rest = rest.slice(tag[0].length); }
  while (rest.length) {
    let m;
    if ((m = rest.match(/^\.([\w-]+)/))) { c.classes.push(m[1]); rest = rest.slice(m[0].length); } else if ((m = rest.match(/^#([\w-]+)/))) { c.attrs.push({ name: 'id', op: '=', val: m[1] }); rest = rest.slice(m[0].length); } else if ((m = rest.match(/^\[([\w:-]+)\s*(?:([~|^$*]?=)\s*"([^"]*)")?\]/))) { c.attrs.push({ name: m[1], op: m[2] || '', val: m[3] }); rest = rest.slice(m[0].length); } else if ((m = rest.match(/^:([\w-]+)(?:\(([^)]*)\))?/))) { c.pseudos.push({ name: m[1], arg: m[2] }); rest = rest.slice(m[0].length); } else return null;
  }
  return c;
}

const TAG_ALIAS = {
  button: ['q-btn', 'button'], tr: ['q-tr', 'tr'], td: ['q-td', 'td'], th: ['q-th', 'th'], table: ['q-table', 'q-markup-table', 'table'],
  input: ['input', 'q-input'], textarea: ['textarea', 'q-input'], i: ['q-icon', 'i'], a: ['a', 'router-link', 'q-btn'], label: ['label'], select: ['q-select', 'select']
};

function tagOk (n, tag) {
  if (!tag) return true;
  const al = TAG_ALIAS[tag] || [tag];
  return al.includes(n.tag.toLowerCase());
}

function classOk (n, cls) {
  if (cls.startsWith('q-')) {
    if (n.tag.toLowerCase() === cls) return true;
    if (cls === 'q-item--clickable') return n.tag === 'q-item' && ('clickable' in n.attrs || ':clickable' in n.attrs);
    if (cls === 'q-btn' && n.tag === 'q-btn-dropdown') return true;
  }
  return hasClass(n, cls);
}

function attrOk (n, a) {
  const name = a.name; const val = a.val;
  if (name === 'class') return true;
  const direct = n.attrs[name]; const bound = n.attrs[':' + name] ?? n.attrs['v-bind:' + name];
  const lit = attrStatic(n, name);
  if (!a.op) return direct !== undefined || bound !== undefined;
  const candidates = [];
  if (direct !== undefined) candidates.push(direct);
  if (lit !== undefined) candidates.push(lit);
  const tpl = bound !== undefined ? String(bound).trim().match(/^`([^`]*)`$/) : null;
  if (candidates.some(v => cmp(v, a.op, val))) return true;
  if (tpl) {
    const prefix = tpl[1].split('${')[0];
    if (a.op === '^=') return prefix.startsWith(val) || val.startsWith(prefix) || prefix === val;
    if (a.op === '=') {
      const re = new RegExp('^' + tpl[1].split(/\$\{[^}]*\}/).map(p => p.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('.+') + '$');
      return re.test(val);
    }
    if (a.op === '*=' || a.op === '$=') return tpl[1].includes(val);
  }
  if (bound !== undefined && /\+/.test(String(bound))) {
    const pm = String(bound).trim().match(/^['"]([^'"]*)['"]\s*\+/);
    if (pm && a.op === '^=') return pm[1].startsWith(val) || val.startsWith(pm[1]);
  }
  return false;
}
function cmp (v, op, val) {
  v = String(v);
  switch (op) {
    case '=': return v === val;
    case '^=': return v.startsWith(val);
    case '$=': return v.endsWith(val);
    case '*=': return v.includes(val);
    case '~=': return v.split(/\s+/).includes(val);
    default: return false;
  }
}

function siblingsOf (n) { return n.parent ? n.parent.children : [n]; }

function pseudoOk (n, p) {
  const sib = siblingsOf(n);
  const idx = sib.indexOf(n);
  const ofType = sib.filter(x => x.tag === n.tag);
  switch (p.name) {
    case 'nth-child': return idx + 1 === Number(p.arg);
    case 'first-child': return idx === 0;
    case 'last-child': return idx === sib.length - 1;
    case 'nth-of-type': return ofType.indexOf(n) + 1 === Number(p.arg);
    case 'first-of-type': return ofType.indexOf(n) === 0;
    case 'last-of-type': return ofType.indexOf(n) === ofType.length - 1;
    default: return true;
  }
}

export function nodeMatches (n, comp) {
  if (!comp) return false;
  if (!tagOk(n, comp.tag)) return false;
  if (!comp.classes.every(c => classOk(n, c))) return false;
  if (!comp.attrs.every(a => attrOk(n, a))) return false;
  if (!comp.pseudos.every(p => pseudoOk(n, p))) return false;
  return true;
}

export function serializeChain (chain) { return chain.map((c, i) => (i === 0 ? '' : (c.comb === '>' ? ' > ' : ' ')) + c.raw).join(''); }

export function queryCss (files, selector) {
  let chain = parseSelector(selector);
  chain = chain.filter(c => !(c.comp && /^(tbody|thead)$/.test(c.comp.tag || '') && !c.comp.classes.length && !c.comp.attrs.length));
  chain.forEach(c => { if (c.comp) c.comp.classes = c.comp.classes.map(x => (x === 'q-table__container' || x === 'q-table__middle' ? 'q-table' : x)); });
  if (!chain.length || chain.some(c => !c.comp)) return null;
  const out = [];
  for (const rec of files) {
    for (const n of rec.nodes) {
      if (!nodeMatches(n, chain[chain.length - 1].comp)) continue;
      if (chainMatches(n, chain, chain.length - 1)) out.push(n);
    }
  }
  return out;
}

function chainMatches (n, chain, i) {
  if (i === 0) return true;
  const comb = chain[i].comb;
  const prevComp = chain[i - 1].comp;
  if (comb === '>') {
    const p = n.parent;
    return !!p && nodeMatches(p, prevComp) && chainMatches(p, chain, i - 1);
  }
  let p = n.parent;
  while (p) {
    if (nodeMatches(p, prevComp) && chainMatches(p, chain, i - 1)) return true;
    p = p.parent;
  }
  return false;
}

function toRegex (t) {
  const parts = t.split(/\{\{.*?\}\}/);
  if (parts.length < 2 || parts.join('').trim().length < 2) return null;
  return new RegExp('^' + parts.map(p => norm(p).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('.*') + '$', 'i');
}

const loose = s => norm(s).toLowerCase().replace(/[\s*:]+$/g, '').trim();

export function textMatches (n, needle, fuzzy) {
  const cmpFn = fuzzy === 2 ? ((a, b) => loose(b).length >= 8 && loose(a).startsWith(loose(b))) : fuzzy ? ((a, b) => loose(a) === loose(b)) : ((a, b) => norm(a).toLowerCase() === b);
  const t = norm(needle).toLowerCase();
  if (!t) return null;
  for (const x of n.texts) if (cmpFn(x, t)) return 'text';
  for (const x of n.interp) { const re = toRegex(x); if (re && re.test(norm(needle))) return 'interp'; }
  for (const a of LABEL_ATTRS) {
    const v = n.attrs[a];
    if (v !== undefined && cmpFn(v, t)) return 'attr:' + a;
    const b = n.attrs[':' + a];
    if (b !== undefined) {
      const s = String(b).trim();
      const lit = s.match(/^(?:'([^']*)'|"([^"]*)")$/);
      if (lit && cmpFn(lit[1] ?? lit[2], t)) return 'attr:' + a;
      const tpl = s.match(/^`([^`]*)`$/);
      if (tpl) { const re = toRegex(tpl[1].replace(/\$\{[^}]*\}/g, '{{x}}')); if (re && re.test(norm(needle))) return 'attr:' + a; }
    }
  }
  return null;
}

export function queryText (files, needle, tag, fuzzy) {
  const out = [];
  for (const rec of files) {
    for (const n of rec.nodes) {
      if (['template', 'script'].includes(n.tag)) continue;
      const how = textMatches(n, needle, fuzzy);
      if (how) out.push({ node: n, how });
    }
  }
  if (tag && out.length > 1) {
    const pref = out.filter(o => { const r = renderedTags(o.node, o.how); return r.includes(tag) || r.includes('*'); });
    if (pref.length) return pref;
  }
  return out;
}

const NATIVE = /^(a|abbr|b|button|code|div|em|form|h[1-6]|i|img|input|label|li|ol|p|pre|select|small|span|strong|table|tbody|td|textarea|th|thead|tr|ul)$/;
export function renderedTags (n, how) {
  const t = n.tag.toLowerCase();
  const m = how.startsWith('attr:') ? LABEL_RENDER[t] : TEXT_RENDER[t];
  if (m) return m;
  return NATIVE.test(t) ? [t] : ['*'];
}

export function queryIcon (files, icon) {
  const out = [];
  for (const rec of files) {
    for (const n of rec.nodes) {
      const ic = attrStatic(n, 'icon') ?? attrStatic(n, 'name');
      if (ic === icon && (n.tag === 'q-btn' || n.tag === 'q-tab' || n.tag === 'q-icon' || ('icon' in n.attrs))) out.push(n);
    }
  }
  const btn = out.filter(n => n.tag === 'q-btn' || n.tag === 'q-tab' || n.tag === 'q-btn-dropdown');
  return btn.length ? btn : out;
}

export function tabConditions (n) {
  const out = [];
  let p = n;
  while (p) {
    const v = p.attrs['v-show'] ?? p.attrs['v-if'] ?? p.attrs['v-else-if'];
    if (v) {
      const m = String(v).trim().match(/^(?:(\w+)\s*={2,3}\s*'([^']+)'|'([^']+)'\s*={2,3}\s*(\w+))$/);
      if (m) out.unshift({ model: m[1] || m[4], name: m[2] || m[3], node: p });
    }
    if (p.tag === 'q-tab-panel' && p.attrs.name) {
      const par = p.parent;
      const model = par && (par.attrs['v-model'] || par.attrs['value']);
      if (model) out.unshift({ model, name: p.attrs.name, node: p, panel: true });
    }
    p = p.parent;
  }
  return out;
}

export function findTab (rec, model, name) {
  return rec.nodes.find(n => n.tag === 'q-tab' && n.attrs.name === name && n.parent && n.parent.tag === 'q-tabs' && (n.parent.attrs['v-model'] === model));
}

export function expansionAncestors (n) {
  const out = [];
  let p = n; let prev = null;
  while (p) {
    if (p.tag === 'q-expansion-item' && prev) {
      const inHeader = headerSlot(prev, p);
      if (!inHeader && !('default-opened' in p.attrs) && !(':default-opened' in p.attrs) && !('v-model' in p.attrs)) out.unshift(p);
    }
    prev = p; p = p.parent;
  }
  return out;
}
function headerSlot (child, expansion) {
  return child.tag === 'template' && Object.keys(child.attrs).some(k => /^(v-slot:header|slot="header"|#header)/.test(k));
}
