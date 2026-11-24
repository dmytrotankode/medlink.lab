import fs from 'fs';
import path from 'path';
import { createRequire } from 'module';
import { fileURLToPath } from 'url';

const here = path.dirname(fileURLToPath(import.meta.url));
export const ROOT = path.resolve(here, '..', '..', '..');
export const WEB = path.join(ROOT, 'src', 'MedLink.LIS.Web');
export const WEB_SRC = path.join(WEB, 'src');
export const SEED_DIR = path.join(ROOT, 'src', 'MedLink.Guide', 'Seed');

const requireWeb = createRequire(path.join(WEB, 'package.json'));
let compiler = null;
function getCompiler () { if (!compiler) compiler = requireWeb('vue-template-compiler'); return compiler; }

export const norm = s => String(s || '').replace(/&nbsp;/g, ' ').replace(/\s+/g, ' ').trim();

export function walkFiles (dir, exts, out) {
  out = out || [];
  for (const f of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, f.name);
    if (f.isDirectory()) { if (f.name !== 'node_modules' && f.name !== '.quasar') walkFiles(p, exts, out); } else if (exts.some(e => f.name.endsWith(e))) out.push(p);
  }
  return out;
}

export function parseVue (file) {
  const text = fs.readFileSync(file, 'utf8');
  const c = getCompiler();
  const sfc = c.parseComponent(text, { pad: false, deindent: false });
  const rec = { file, text, nodes: [], script: sfc.script ? sfc.script.content : '', errors: [] };
  if (!sfc.template || !sfc.template.content) return rec;
  const base = sfc.template.start + (sfc.template.content.length - sfc.template.content.trimStart().length);
  const res = c.compile(sfc.template.content, { outputSourceRange: true, whitespace: 'preserve', comments: false });
  rec.errors = res.errors || [];
  const seen = new Set();
  const visit = (el, parent) => {
    if (!el || seen.has(el)) return;
    seen.add(el);
    if (el.type === 1) {
      const n = {
        file, tag: el.tag, attrs: Object.assign({}, el.attrsMap || {}), parent: parent || null, children: [],
        start: base + el.start, startTagEnd: base + (el.start + 1 + el.tag.length), end: base + el.end, el,
        texts: [], interp: []
      };
      n.ok = text.substr(n.start, 1 + el.tag.length) === '<' + el.tag;
      rec.nodes.push(n);
      if (parent) parent.children.push(n);
      for (const ch of el.children || []) {
        if (ch.type === 3 && ch.text && ch.text.trim()) n.texts.push(norm(ch.text));
        else if (ch.type === 2 && ch.text) n.interp.push(norm(ch.text));
      }
      for (const ch of el.children || []) visit(ch, n);
      for (const ic of el.ifConditions || []) if (ic.block !== el) visit(ic.block, parent || null);
      const slots = el.scopedSlots || {};
      for (const k of Object.keys(slots)) visit(slots[k], n);
    }
  };
  visit(res.ast, null);
  return rec;
}

function resolveImport (from, spec, aliasRoots) {
  let base = null;
  if (spec.startsWith('.')) base = path.normalize(path.join(path.dirname(from), spec));
  else if (spec.startsWith('@/')) base = path.join(WEB_SRC, spec.slice(2));
  else if (aliasRoots.includes(spec.split('/')[0])) base = path.join(WEB_SRC, spec);
  if (!base) return null;
  for (const c of [base, base + '.vue', base + '.js', path.join(base, 'index.js')]) {
    if (fs.existsSync(c) && fs.statSync(c).isFile() && /\.(vue|js)$/.test(c)) return path.normalize(c);
  }
  return null;
}

export class VueIndex {
  constructor () {
    this.files = new Map();
    for (const f of walkFiles(WEB_SRC, ['.vue'])) this.files.set(path.normalize(f), parseVue(f));
    this.allJs = new Map();
    for (const f of walkFiles(WEB_SRC, ['.js'])) this.allJs.set(path.normalize(f), fs.readFileSync(f, 'utf8'));
    this.aliasRoots = ['pages', 'components', 'layouts', 'mixins', 'utils', 'services', 'boot'];
    this.routes = this.parseRoutes();
  }

  allText () {
    if (!this._all) this._all = [...[...this.files.values()].map(r => r.text), ...this.allJs.values()].join('\n');
    return this._all;
  }

  parseRoutes () {
    const out = new Map();
    const f = path.join(WEB_SRC, 'router', 'laboratoryRoutes.js');
    const txt = fs.readFileSync(f, 'utf8');
    for (const m of txt.matchAll(/lab\('([^']+)'[\s\S]*?import\('([^']+)'\)/g)) {
      out.set('/laboratory/' + m[1], path.normalize(path.join(WEB_SRC, m[2])));
    }
    return out;
  }

  deps (start) {
    const seen = new Set(); const todo = [start];
    while (todo.length) {
      const f = todo.pop();
      if (seen.has(f)) continue;
      seen.add(f);
      const rec = this.files.get(f);
      const code = rec ? rec.text : (this.allJs.get(f) || '');
      for (const m of code.matchAll(/(?:from\s+|import\s*\(\s*|import\s+|require\(\s*)['"]([^'"]+)['"]/g)) {
        const r = resolveImport(f, m[1], this.aliasRoots);
        if (r) todo.push(r);
      }
    }
    return [...seen].filter(f => this.files.has(f));
  }

  pageForRoute (route) {
    const r = String(route || '').split('?')[0];
    let page = this.routes.get(r);
    if (!page) {
      for (const [pattern, file] of this.routes) {
        if (!pattern.includes(':')) continue;
        const re = new RegExp('^' + pattern.replace(/:[A-Za-z_]+/g, '[^/]+') + '$');
        if (re.test(r)) { page = file; break; }
      }
    }
    return page || null;
  }

  filesForRoute (route) {
    const page = this.pageForRoute(route);
    return page ? this.deps(page) : null;
  }
}

export function attrStatic (n, name) {
  if (name in n.attrs) return n.attrs[name];
  const b = n.attrs[':' + name] ?? n.attrs['v-bind:' + name];
  if (b === undefined) return undefined;
  const m = String(b).trim().match(/^(?:'([^'$]*)'|"([^"$]*)"|`([^`$]*)`)$/);
  return m ? (m[1] ?? m[2] ?? m[3]) : undefined;
}

export function hasClass (n, cls) {
  const c = (n.attrs.class || '') + ' ' + (n.attrs[':class'] || '');
  return new RegExp('(^|[\\s\'"`])' + cls.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '($|[\\s\'"`])').test(c);
}

export function ancestors (n) {
  const out = []; let p = n.parent;
  while (p) { out.push(p); p = p.parent; }
  return out;
}
