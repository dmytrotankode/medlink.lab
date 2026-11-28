// Виявлення необроблених україномовних рядків у .vue/.js (FR-TND-011).
// Запуск: node tools/i18n/extract.mjs [--json out.json] [--report docs/analysis/I18N_COVERAGE_....md] [--max-raw N]
// «Оброблений» рядок: текст у $tr('…')/$t('…')/| tr/ tr('…'); усе інше з кирилицею — «необроблене».
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web/src');
const CYR = /[А-Яа-яІіЇїЄєҐґ]/;
const SKIP_DIRS = new Set(['node_modules', 'i18n', 'statics']); // statics — сторонні бібліотеки (euscp.js, 8 МБ) і окремі сторінки входу

export function walk (dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (SKIP_DIRS.has(e.name)) continue;
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out);
    else if (/\.(vue|js)$/.test(e.name)) out.push(p);
  }
  return out;
}

function stripComments (src, isVue) {
  let s = src.replace(/\/\*[\s\S]*?\*\//g, m => m.replace(/[^\n]/g, ' '));
  s = s.replace(/(^|[^:'"`\\])\/\/[^\n]*/g, (m, a) => a + ' '.repeat(m.length - a.length));
  if (isVue) s = s.replace(/<!--[\s\S]*?-->/g, m => m.replace(/[^\n]/g, ' '));
  return s;
}

/** Повертає масив { line, text, handled, kind } для файлу. */
export function scanFile (file) {
  const src = fs.readFileSync(file, 'utf8');
  const isVue = file.endsWith('.vue');
  const s = stripComments(src, isVue);
  const res = [];
  const lineOf = i => s.slice(0, i).split('\n').length;
  const add = (i, text, handled, kind) => { if (CYR.test(text)) res.push({ line: lineOf(i), text: text.trim(), handled, kind }); };
  // 1) обгорнуті виклики
  const handledSpans = [];
  const callRe = /(?:\$tr|\$t|_tr|\btr|\bt)\(\s*(['"`])((?:\\.|(?!\1).)*?)\1/g;
  let m;
  while ((m = callRe.exec(s))) { add(m.index, m[2], true, 'call'); handledSpans.push([m.index, m.index + m[0].length]); }
  const filtRe = /(['"`])((?:\\.|(?!\1).)*?)\1\s*\|\s*tr\b/g;
  while ((m = filtRe.exec(s))) { add(m.index, m[2], true, 'filter'); handledSpans.push([m.index, m.index + m[0].length]); }
  const inHandled = i => handledSpans.some(([a, b]) => i >= a && i < b);
  const tplMatch = isVue ? /<template[\s\S]*<\/template>/.exec(s) : null;
  const tplStart = tplMatch ? tplMatch.index : -1;
  const tplEnd = tplMatch ? tplMatch.index + tplMatch[0].length : -1;
  // 2) текстові вузли шаблону
  if (tplMatch) {
    const textRe = />([^<>]*[А-Яа-яІіЇїЄєҐґ][^<>]*)</g;
    while ((m = textRe.exec(s))) {
      if (m.index < tplStart || m.index > tplEnd) continue;
      const raw = m[1];
      if (/\{\{[\s\S]*\|\s*tr\s*\}\}/.test(raw) || /\{\{\s*\$t[r]?\(/.test(raw)) { if (!/[А-Яа-яІіЇїЄєҐґ]/.test(raw.replace(/\{\{[\s\S]*?\}\}/g, ''))) continue; }
      const plain = raw.replace(/\{\{[\s\S]*?\}\}/g, ' ');
      if (CYR.test(plain)) add(m.index + 1, plain.replace(/\s+/g, ' '), false, 'text');
    }
    const attrRe = /\s(label|title|placeholder|hint|caption|message|alt|aria-label|content|tooltip|prefix|suffix|stack-label|no-data-label|header|name|unit|bottom-slots|error-message|text)="([^"]*[А-Яа-яІіЇїЄєҐґ][^"]*)"/g;
    while ((m = attrRe.exec(s))) {
      if (m.index < tplStart || m.index > tplEnd) continue;
      add(m.index, m[2], false, 'attr');
    }
  }
  // 3) рядкові літерали у скрипті
  const scriptRe = /(['"`])((?:\\.|(?!\1)[^\n])*?)\1/g;
  const scriptBody = isVue ? (() => { const sm = /<script[^>]*>([\s\S]*?)<\/script>/.exec(s); return sm ? { text: sm[1], off: sm.index + sm[0].indexOf(sm[1]) } : null; })() : { text: s, off: 0 };
  if (scriptBody) {
    while ((m = scriptRe.exec(scriptBody.text))) {
      if (!CYR.test(m[2])) continue;
      const abs = scriptBody.off + m.index;
      if (inHandled(abs)) continue;
      add(abs, m[2], false, 'script');
    }
  }
  return res;
}

export function scanAll () {
  const out = {};
  for (const f of walk(root)) {
    const r = scanFile(f);
    if (r.length) out[path.relative(root, f).split(path.sep).join('/')] = r;
  }
  return out;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const arg = n => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : null; };
  const all = scanAll();
  let raw = 0, done = 0; const rawUniq = new Set(), doneUniq = new Set();
  const perFile = [];
  for (const [f, rows] of Object.entries(all)) {
    const isRoute = f.startsWith('router/'); // назви маршрутів перекладаються під час показу (tr(title)) — у словнику
    const r = rows.filter(x => !x.handled && !isRoute), d = rows.filter(x => x.handled || isRoute);
    raw += r.length; done += d.length; r.forEach(x => rawUniq.add(x.text)); d.forEach(x => doneUniq.add(x.text));
    perFile.push({ f, raw: r.length, done: d.length });
  }
  perFile.sort((a, b) => b.raw - a.raw);
  console.log(`i18n coverage: handled=${done} raw=${raw} rawUnique=${rawUniq.size} files=${perFile.length}`);
  if (arg('--json')) fs.writeFileSync(arg('--json'), JSON.stringify(all, null, 1));
  if (arg('--report')) {
    const date = new Date().toISOString().slice(0, 10);
    const lines = [`# Покриття i18n тіл сторінок (${date})`, '', `Згенеровано \`node tools/i18n/extract.mjs --report …\`.`, '',
      `- було до роботи (база 6ccdee4): оброблено 0 входжень, необроблено 7913 (5286 унікальних)`, '',
      `- оброблено ($tr/$t/| tr): **${done}** входжень (${doneUniq.size} унікальних)`,
      `- необроблено: **${raw}** входжень (${rawUniq.size} унікальних) у ${perFile.filter(p => p.raw).length} файлах`, '',
      '| Файл | необроблено | оброблено |', '|---|---:|---:|', ...perFile.slice(0, 80).map(p => `| ${p.f} | ${p.raw} | ${p.done} |`)];
    fs.writeFileSync(arg('--report'), lines.join('\n') + '\n');
  }
  const max = arg('--max-raw');
  if (max !== null && raw > Number(max)) { console.error(`raw ${raw} > max ${max}`); process.exit(1); }
}
