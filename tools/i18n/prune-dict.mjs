// Прибирання з словників uk/en записів, яких немає в поточному коді (FR-TND-011).
//   node tools/i18n/prune-dict.mjs [--write]
// Залишає: (а) b.* ключі, чий український текст є у виклику $tr/_tr/| tr або в назві маршруту; (б) іменовані ключі,
// що згадані в коді літерально, а також службові групи (status/flag/role/badge/common/header/settings), які
// підставляються динамічно; (в) іменовані menu./menuGroup./route. ключі, чий текст є в коді.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { walk } from './extract.mjs';
import { collect } from './build-dict.mjs';

const web = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web/src');
const ukPath = path.join(web, 'i18n/uk.json');
const enPath = path.join(web, 'i18n/en.json');
const uk = JSON.parse(fs.readFileSync(ukPath, 'utf8'));
const en = JSON.parse(fs.readFileSync(enPath, 'utf8'));
const used = new Set([...collect().values()]);
let src = '';
for (const f of walk(web)) src += fs.readFileSync(f, 'utf8');
const dynamic = /^(status|flag|role|badge|common|header|settings)\./;
const outUk = {};
const outEn = {};
let dropped = 0;
for (const k of Object.keys(uk)) {
  const keep = k.startsWith('b.')
    ? used.has(uk[k])
    : (dynamic.test(k) || src.includes(`'${k}'`) || src.includes(`"${k}"`) || used.has(uk[k]));
  if (keep) { outUk[k] = uk[k]; outEn[k] = en[k]; } else dropped++;
}
console.log(`kept ${Object.keys(outUk).length}, dropped ${dropped}`);
if (process.argv.includes('--write')) {
  fs.writeFileSync(ukPath, JSON.stringify(outUk, null, 2) + '\n');
  fs.writeFileSync(enPath, JSON.stringify(outEn, null, 2) + '\n');
}
