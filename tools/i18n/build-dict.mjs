// Збирання словників i18n (FR-TND-011).
//   node tools/i18n/build-dict.mjs --todo out.tsv        — тексти з коду ($tr/_tr/назви маршрутів), яких ще немає в uk.json: «ключ<TAB>текст»
//   node tools/i18n/build-dict.mjs --merge dir [--write] — додати переклади з dir/*.tsv («ключ<TAB>англійський текст») в uk.json і en.json
// Ключ тексту: b.<sha1(текст)[0..10]> (див. codemod.mjs). Набори ключів uk/en лишаються однаковими.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { walk, scanFile } from './extract.mjs';
import { keyOf } from './codemod.mjs';

const BS = String.fromCharCode(92);
const web = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web/src');
const ukPath = path.join(web, 'i18n/uk.json');
const enPath = path.join(web, 'i18n/en.json');
const uk = JSON.parse(fs.readFileSync(ukPath, 'utf8'));
const en = JSON.parse(fs.readFileSync(enPath, 'utf8'));
const known = new Set(Object.values(uk));

function unesc (t) {
  return t.split(BS + BS).join('\u0000').split(BS + "'").join("'").split(BS + '"').join('"').split(BS + 'n').join('\n').split('\u0000').join(BS);
}

/** Усі тексти, що мають бути у словнику: обгорнуті у коді + назви маршрутів. */
export function collect () {
  const texts = new Map();
  for (const f of walk(web)) {
    const rel = path.relative(web, f).split(path.sep).join('/');
    for (const r of scanFile(f)) {
      if (!r.handled && !rel.startsWith('router/')) continue;
      const t = unesc(r.text).trim();
      if (t) texts.set(keyOf(t), t);
    }
  }
  return texts;
}

const args = process.argv.slice(2);
const arg = n => { const i = args.indexOf(n); return i >= 0 ? args[i + 1] : null; };
const all = collect();
const missing = [...all].filter(([, t]) => !known.has(t));
if (arg('--todo')) {
  fs.writeFileSync(arg('--todo'), missing.map(([k, t]) => k + '\t' + t.split('\n').join(BS + 'n')).join('\n') + '\n');
  console.log(`texts in code: ${all.size}, not in dictionary: ${missing.length}`);
}
if (arg('--merge')) {
  const dir = arg('--merge');
  const tr = new Map();
  for (const f of fs.readdirSync(dir).filter(x => x.endsWith('.tsv'))) {
    for (const line of fs.readFileSync(path.join(dir, f), 'utf8').split(/\r?\n/)) {
      const i = line.indexOf('\t');
      if (i > 0) tr.set(line.slice(0, i), unesc(line.slice(i + 1)).trim());
    }
  }
  let added = 0;
  let noTr = 0;
  for (const [k, t] of missing) {
    const e = tr.get(k);
    if (!e) { noTr++; continue; }
    uk[k] = t; en[k] = e; added++;
  }
  console.log(`merged ${added}, without translation ${noTr}`);
  if (args.includes('--write')) {
    fs.writeFileSync(ukPath, JSON.stringify(uk, null, 2) + '\n');
    fs.writeFileSync(enPath, JSON.stringify(en, null, 2) + '\n');
  }
}
