// Перевірка синтаксису .vue/.js після кодмоду: компіляція шаблонів (vue-template-compiler) і розбір скриптів (@babel/parser).
//   node tools/i18n/validate-syntax.mjs
import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { walk } from './extract.mjs';

const web = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/MedLink.LIS.Web');
const require = createRequire(path.join(web, 'package.json'));
const compiler = require('vue-template-compiler');
const parser = require('@babel/parser');
const transpile = require('vue-template-es2015-compiler'); // той самий ES2015-транспайлер, що й у збірці Quasar (buble)
let bad = 0;
let total = 0;
for (const f of walk(path.join(web, 'src'))) {
  const src = fs.readFileSync(f, 'utf8');
  total++;
  const rel = path.relative(web, f);
  try {
    let script = src;
    if (f.endsWith('.vue')) {
      const sfc = compiler.parseComponent(src);
      if (sfc.template) {
        const r = compiler.compile(sfc.template.content);
        if (r.errors.length) { bad++; console.log('TEMPLATE', rel, r.errors.slice(0, 3).join(' | ')); } else { try { transpile('function render(){' + r.render + '}'); } catch (e) { bad++; console.log('BUBLE', rel, e.message, ' near: ', String(r.render).slice(Math.max(0, (e.pos || 0) - 120 - 20), (e.pos || 0) + 40)); } }
      }
      script = sfc.script ? sfc.script.content : '';
    }
    parser.parse(script, { sourceType: 'module', plugins: ['dynamicImport', 'optionalChaining', 'nullishCoalescingOperator', 'classProperties', 'objectRestSpread'] });
  } catch (e) { bad++; console.log('SCRIPT', rel, e.message); }
}
console.log(`checked ${total} files, errors ${bad}`);
process.exit(bad ? 1 : 0);
