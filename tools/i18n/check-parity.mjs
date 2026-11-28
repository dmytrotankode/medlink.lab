// Перевірка паритету словників uk/en (FR-TND-011) і покриття перекладів. Запуск у CI: node tools/i18n/check-parity.mjs
//  1) набори ключів uk.json і en.json збігаються; 2) немає порожніх значень;
//  3) плейсхолдери {0}/{name} в uk і en однакові; 4) кожен текст у $tr/_tr у коді має запис у словнику.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { walk, scanFile } from './extract.mjs';

const web = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web/src');
const uk = JSON.parse(fs.readFileSync(path.join(web, 'i18n/uk.json'), 'utf8'));
const en = JSON.parse(fs.readFileSync(path.join(web, 'i18n/en.json'), 'utf8'));
const errors = [];
const ku = Object.keys(uk);
const ke = new Set(Object.keys(en));
ku.filter(k => !ke.has(k)).forEach(k => errors.push(`немає в en.json: ${k}`));
const kus = new Set(ku);
[...ke].filter(k => !kus.has(k)).forEach(k => errors.push(`немає в uk.json: ${k}`));
const ph = s => (String(s).match(/\{\w+\}/g) || []).sort().join(',');
for (const k of ku) {
  if (!String(uk[k]).trim() || !String(en[k] === undefined ? '' : en[k]).trim()) errors.push(`порожнє значення: ${k}`);
  else if (ph(uk[k]) !== ph(en[k])) errors.push(`різні плейсхолдери: ${k}`);
}
const BS = String.fromCharCode(92);
const known = new Set(Object.values(uk));
let checked = 0;
for (const f of walk(web)) {
  for (const r of scanFile(f)) {
    if (!r.handled) continue;
    const t = r.text.split(BS + BS).join('\u0000').split(BS + "'").join("'").split(BS + 'n').join('\n').split('\u0000').join(BS).trim();
    checked++;
    if (t && !known.has(t)) errors.push(`${path.relative(web, f)}:${r.line}: текст без запису у словнику: ${t.slice(0, 60)}`);
  }
}
console.log(`i18n parity: keys=${ku.length}, code strings checked=${checked}, errors=${errors.length}`);
if (errors.length) { console.error(errors.slice(0, 40).join('\n')); process.exit(1); }
