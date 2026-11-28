// Кодмод i18n (FR-TND-011): обгортає україномовні тексти у .vue/.js викликами $tr(...) / _tr(...).
//   node tools/i18n/codemod.mjs [--write] [--dump strings.json]
// Без --write — суха перевірка (статистика). Ключі словника: b.<sha1(текст)[0..10]>; $tr шукає переклад за українським текстом.
// Шаблони: текстові вузли, статичні атрибути (label/title/…), рядкові літерали у виразах {{ }} та :атрибутах.
// Скрипти: літерали лише у «показових» контекстах (label/message/title/…, notifyOk(…) тощо), порівняння і ключі не чіпаються.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { walk } from './extract.mjs';

const BS = String.fromCharCode(92);
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web/src');
const CYR = /[А-Яа-яІіЇїЄєҐґ]/;
const SKIP_FILES = new Set(['utils/worklistView.js', 'utils/differentialCounter.js', 'utils/citoSla.js', 'utils/orderWarnings.js', 'utils/tableExport.js', 'statics/stand-login.js', 'statics/silent-renew.js']);
// router/*.js — назви маршрутів переносяться в evomis без змін; перекладаються під час показу (router/index.js: tr(title))
const SKIP_PREFIX = ['router/'];
// файли-довідники: обгортаємо всі значення (крім технічних ключів); мова застосовується при завантаженні сторінки
const DATA_FILES = new Set(['pages/dictionaries/dictionarySchemas.js', 'utils/auditLabels.js', 'utils/statuses.js']);
// файли, де україномовні літерали є значеннями, що надсилаються в API або порівнюються з даними (під час --broad не чіпаються)
const BROAD_EXCLUDE = new Set(['components/samples/RejectSampleDialog.vue']);
const TECH_KEYS = ['value', 'code', 'name', 'key', 'field', 'id', 'color', 'icon', 'type', 'dict', 'labelField', 'valueField', 'default', 'textColor'];

const ATTRS = new Set(['label', 'title', 'no-data-label', 'aria-label', 'hint', 'subtitle', 'placeholder', 'ok-label', 'message', 'suffix', 'prefix',
  'detail', 'error-message', 'rows-per-page-label', 'alt', 'reason-label', 'caption', 'stack-label', 'no-results-label', 'cancel-label', 'description', 'text-label', 'bottom-label']);
const BOUND_SKIP = new Set([':key', ':value', ':name', ':val', ':id', ':to', ':href', ':src', ':ref', ':class', ':style']);
const KEYS = ['label', 'message', 'caption', 'title', 'hint', 'placeholder', 'error', 'description', 'subtitle', 'tooltip', 'header', 'success', 'cancel',
  'ok', 'detail', 'reason', 'okLabel', 'cancelLabel', 'emptyText', 'noDataLabel', 'suffix', 'prefix', 'text'];
const SCRIPT_KEYS = KEYS.filter(k => k !== 'text');
const CALLEES = ['notifyOk', 'fail', 'ask', 'say', 'notify', 'toast', 'alert', 'showError', 'showWarning', 'notifyError', 'notifyWarn'];

export const keyOf = text => 'b.' + crypto.createHash('sha1').update(text).digest('hex').slice(0, 10);

/** Звіт: усі знайдені тексти → ключ. */
export const found = new Map();
const stats = { text: 0, attr: 0, expr: 0, script: 0, skipped: [] };

function esc (s) { return s.split(BS).join(BS + BS).split("'").join(BS + "'").split('\n').join(BS + 'n'); }
function reg (text) { found.set(keyOf(text), text); }

/** Розбір літерала: повертає { text, params } або null, якщо є складні escape/вирази. */
function parseLiteral (q, body) {
  if (q === '`') {
    const params = [];
    let bad = false;
    const t = body.replace(/\$\{([^{}`]*)\}/g, (m, e) => { params.push(e.trim()); return '{' + (params.length - 1) + '}'; });
    if (/\$\{|`/.test(t)) bad = true;
    if (bad) return null;
    return unescape(t, params);
  }
  return unescape(body, []);
}
function unescape (t, params) {
  if (new RegExp(BS + BS + '[^' + BS + '\'"n]').test(t.split(BS + BS).join(''))) return null;
  const out = t.split(BS + BS).join('\u0000').split(BS + "'").join("'").split(BS + '"').join('"').split(BS + 'n').join('\n').split('\u0000').join(BS);
  return { text: out, params };
}

function prevCtx (code, start) { return code.slice(Math.max(0, start - 240), start); }

/** Чи є літерал значенням «показового» поля. mode: 'tpl' | 'script'. */
function eligible (code, start, end, mode) {
  const prev = prevCtx(code, start);
  const next = code.slice(end, end + 12);
  const pt = prev.replace(/\s+$/, '');
  const nt = next.replace(/^\s+/, '');
  if (/(\$tr|\$t|\btr|_tr|\bt)\($/.test(pt)) return false;
  if (/[=!]==?$/.test(pt) || /^[=!]==?/.test(nt)) return false;
  if (/\bcase$/.test(pt)) return false;
  if (/\.(includes|indexOf|startsWith|endsWith|split|replace|replaceAll|match|test|get|has|lastIndexOf|localeCompare|join|exec|set|querySelector|getItem|setItem)\($/.test(pt)) return false;
  if (/\b(import|from)$/.test(pt) || /\brequire\($/.test(pt)) return false;
  if (/\[$/.test(pt) && /^\]/.test(nt)) return false;
  if (/^:/.test(nt) && /[{,]$/.test(pt)) return false; // ключ об'єкта
  if (/^\)\s*(===|!==)/.test(nt)) return false;
  if (/\bin$/.test(pt)) return false;
  // властивість-значення: key: 'Cyr'
  const km = /(?:^|[^\w$.])([\w$]+)\s*:[^,;{}]*$/.exec(pt + ' ') || null;
  if (mode === 'tpl') {
    const direct = /(?:^|[^\w$.'"])([\w$]+)\s*:\s*$/.exec(pt);
    if (direct) return KEYS.includes(direct[1]);
    return true; // тернарні гілки, конкатенація, аргументи
  }
  // script
  if (mode === 'all') {
    const dk = /(?:^|[^\w$.'"])([\w$]+)\s*:\s*$/.exec(pt);
    return !(dk && TECH_KEYS.includes(dk[1]));
  }
  if (km && SCRIPT_KEYS.includes(km[1])) return true;
  if (/\b(?:userMessage|message)\s*\|\|\s*$/.test(pt)) return true;
  if (/(?:^|[;{}\n])\s*(?:this\.|const |let |var )?[\w$.]*(?:error|message|msg|hint|warn|label|title|caption|info|notice)\w*\s*=[^;=]*$/i.test(pt)) return true;
  const cm = new RegExp('(?:^|[^\\w$])(?:' + CALLEES.join('|') + ')\\([^;]*$').test(pt);
  if (cm) return true;
  if (/\bnew Error\([^;]*$/.test(pt)) return true;
  if (/(?:^|[^\w$.])(?:m|parts|missing|msgs|errors|warnings)\.push\($/.test(pt)) return true;
  return false;
}

/** Обгортає літерали у фрагменті коду. mode: 'tpl' | 'script'. Повертає { code, n }. */
export function wrapLiterals (code, fn, mode) {
  let out = '';
  let i = 0;
  let n = 0;
  const L = code.length;
  while (i < L) {
    const c = code[i];
    if (c === '/' && code[i + 1] === '/') { const e = code.indexOf('\n', i); const j = e < 0 ? L : e; out += code.slice(i, j); i = j; continue; }
    if (c === '/' && code[i + 1] === '*') { const e = code.indexOf('*/', i + 2); const j = e < 0 ? L : e + 2; out += code.slice(i, j); i = j; continue; }
    if (c === "'" || c === '"' || c === '`') {
      let j = i + 1;
      while (j < L) {
        if (code[j] === BS) { j += 2; continue; }
        if (c === '`' && code[j] === '$' && code[j + 1] === '{') { // вкладений вираз — шукаємо парну }
          let d = 1; j += 2;
          while (j < L && d > 0) { if (code[j] === '{') d++; else if (code[j] === '}') d--; j++; }
          continue;
        }
        if (code[j] === c) break;
        if (c !== '`' && code[j] === '\n') break;
        j++;
      }
      const body = code.slice(i + 1, j);
      const end = j + 1;
      let rep = null;
      if (CYR.test(body) && j < L && code[j] === c) {
        const lit = parseLiteral(c, body);
        if (lit && eligible(code, i, end, mode)) {
          const lead = /^\s*/.exec(lit.text)[0];
          const trail = /\s*$/.exec(lit.text)[0];
          const core = lit.text.trim();
          if (core && CYR.test(core)) {
            reg(core);
            const call = fn + "('" + esc(core) + "'" + (lit.params.length ? ', [' + lit.params.join(', ') + ']' : '') + ')';
            const L1 = lead ? "'" + esc(lead) + "' + " : '';
            const T1 = trail ? " + '" + esc(trail) + "'" : '';
            rep = (L1 || T1) ? '(' + L1 + call + T1 + ')' : call;
            n++;
          }
        }
      }
      out += rep !== null ? rep : code.slice(i, end);
      i = end;
      continue;
    }
    out += c;
    i++;
  }
  return { code: out, n };
}

// ---------- шаблон ----------
function mixedToCall (raw) {
  // raw без < > ; повертає { lead, trail, call } або null
  const parts = [];
  const params = [];
  let last = 0;
  let m;
  const re = /\{\{([\s\S]*?)\}\}/g;
  let text = '';
  while ((m = re.exec(raw))) {
    text += raw.slice(last, m.index);
    const expr = m[1].trim();
    let pe = expr;
    if (/(^|[^|])\|(?!\|)/.test(expr)) {
      const segs = expr.split(/(?<!\|)\|(?!\|)/).map(x => x.trim());
      pe = segs[0];
      for (const f of segs.slice(1)) {
        const fm = /^([\w$]+)\s*(?:\(([\s\S]*)\))?$/.exec(f);
        if (!fm) return { skip: 'filter' };
        pe = "_f('" + fm[1] + "')(" + pe + (fm[2] ? ', ' + fm[2] : '') + ')';
      }
    }
    params.push(pe);
    text += '{' + (params.length - 1) + '}';
    last = m.index + m[0].length;
  }
  text += raw.slice(last);
  void parts;
  if (!CYR.test(text)) return null;
  if (/&[#\w]+;/.test(text)) return { skip: 'entity' };
  const lead = /^\s*/.exec(raw)[0];
  const trail = /\s*$/.exec(raw)[0];
  const core = text.replace(/\s+/g, ' ').trim();
  reg(core);
  return { lead, trail, core, params };
}

function transformTemplate (tpl) {
  let n = 0;
  // 1) атрибути
  tpl = tpl.replace(/(\s)([:@#]?[\w.:-]+|v-[\w:.-]+)="([^"]*)"/g, (all, ws, name, val) => {
    if (!CYR.test(val)) return all;
    if (!name.startsWith(':') && !name.startsWith('@') && !name.startsWith('v-') && !name.startsWith('#')) {
      if (!ATTRS.has(name)) { stats.skipped.push('attr:' + name); return all; }
      if (/&[#\w]+;/.test(val)) { stats.skipped.push('attr-entity'); return all; }
      const core = val.replace(/\s+/g, ' ').trim();
      reg(core);
      stats.attr++;
      return ws + ':' + name + '="$tr(\'' + esc(core) + '\')"';
    }
    if (name.startsWith(':') && !BOUND_SKIP.has(name)) {
      const r = wrapLiterals(val, '$tr', 'tpl');
      if (r.n) { stats.expr += r.n; return ws + name + '="' + r.code + '"'; }
    }
    return all;
  });
  // 2) текстові вузли
  tpl = tpl.replace(/>([^<>]*[А-Яа-яІіЇїЄєҐґ][^<>]*)</g, (all, raw, offset, whole) => {
    const before = whole.slice(0, offset);
    if (before.lastIndexOf('{{') > before.lastIndexOf('}}')) { stats.skipped.push('text:inside-mustache'); return all; } // «>» усередині виразу {{ a >= b }}
    if ((raw.match(/{{/g) || []).length !== (raw.match(/}}/g) || []).length) { stats.skipped.push('text:unbalanced'); return all; }
    const r = mixedToCall(raw);
    if (!r) return all;
    if (r.skip) { stats.skipped.push('text:' + r.skip); return all; }
    stats.text++;
    const ps = r.params.length ? ', [' + r.params.join(', ') + ']' : '';
    return '>' + r.lead + '{{ $tr(\'' + esc(r.core) + '\'' + ps + ') }}' + r.trail + '<';
  });
  // 3) літерали у решті мустаж-виразів
  tpl = tpl.replace(/\{\{([\s\S]*?)\}\}/g, (all, expr) => {
    if (!CYR.test(expr)) return all;
    const r = wrapLiterals(expr, '$tr', 'tpl');
    if (r.n) { stats.expr += r.n; return '{{' + r.code + '}}'; }
    return all;
  });
  return tpl;
}

export function transformVue (src, scriptMode = 'script') {
  const tm = /<template[^>]*>[\s\S]*<\/template>/.exec(src);
  let out = src;
  if (tm) out = out.slice(0, tm.index) + transformTemplate(tm[0]) + out.slice(tm.index + tm[0].length);
  const sm = /(<script[^>]*>)([\s\S]*?)(<\/script>)/.exec(out);
  if (sm) {
    const r = wrapLiterals(sm[2], '_tr', scriptMode);
    if (r.n) {
      stats.script += r.n;
      const body = addImport(r.code);
      out = out.slice(0, sm.index) + sm[1] + body + sm[3] + out.slice(sm.index + sm[0].length);
    }
  }
  return out;
}

function addImport (code) {
  if (/import\s*\{[^}]*\btr as _tr\b/.test(code)) return code;
  return "\nimport { tr as _tr } from '@/i18n';\n" + code;
}

export function transformJs (src, mode = 'script') {
  const r = wrapLiterals(src, '_tr', mode);
  if (!r.n) return src;
  stats.script += r.n;
  return addImport(r.code).replace(/^\n/, '');
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const write = args.includes('--write');
  const broad = args.includes('--broad');
  const dump = args.includes('--dump') ? args[args.indexOf('--dump') + 1] : null;
  let changed = 0;
  for (const f of walk(root)) {
    const rel = path.relative(root, f).split(path.sep).join('/');
    if (SKIP_FILES.has(rel) || SKIP_PREFIX.some(p => rel.startsWith(p))) continue;
    const src = fs.readFileSync(f, 'utf8');
    // --broad: усі «показові» літерали в скриптах (порівняння, ключі, пошукові підрядки й технічні поля eligible() відсіює); BROAD_EXCLUDE — файли, де текст є значенням для API
    const mode = DATA_FILES.has(rel) || (broad && !BROAD_EXCLUDE.has(rel)) ? 'all' : 'script';
    const out = f.endsWith('.vue') ? transformVue(src, mode) : transformJs(src, mode);
    if (out !== src) { changed++; if (write) fs.writeFileSync(f, out); }
  }
  const sk = {};
  stats.skipped.forEach(s => { sk[s] = (sk[s] || 0) + 1; });
  console.log(`changed files=${changed} text=${stats.text} attr=${stats.attr} expr=${stats.expr} script=${stats.script} unique=${found.size}`, sk);
  if (dump) fs.writeFileSync(dump, JSON.stringify(Object.fromEntries(found), null, 1));
}
