// Безпечна підготовка стенду ХОКЛ до запису ролика (F3). Нічого не скидає і не перебудовує історію.
//
//   node tools/demo/hokl-prepare-stand.mjs prepare   POST /stand-console/prepare
//   node tools/demo/hokl-prepare-stand.mjs status    стан пульта показу й кількості даних
//
// Що робить prepare (на боці сервера, HoklDemoSeeder.PrepareAsync):
//   1. видаляє тимчасові картки масового надходження («Невідомий ддММ-NN») разом із їхніми замовленнями, пробами, результатами й усім, що на них посилається
//      (рекурсивно за зовнішніми ключами, лише ці пацієнти; решта даних лишається);
//   2. закриває незавершені замовлення старші за 12 год (CITO — після строку 45 хв) із реалістичним TAT і дзвінками за критичними значеннями;
//   3. створює 6–9 свіжих відкритих CITO (строк уточнюється в межах 45 хв) і ~45 поточних замовлень за останні 3 год;
//   4. наповнює електронну чергу й журнал відділення за сьогодні.
// Операція повторювана: запускати перед кожним записом (після неї «Відкриті CITO» — кілька, «Прострочені» — 0).
//
// На відміну від `prep-hokl-stand.mjs all --reset` (tools/video/pres), що через POST /stand-console/reset ВИДАЛЯЄ всі замовлення й пацієнтів
// організації та ~4 хв будує 90 днів історії заново, prepare зберігає історію, показники й усе, що наповнено для екранів.
//
// Змінні: VIDEO_BASE (типово https://med-one.avowiz.com/lab-v2). Вхід стенду видає один дійсний токен на співробітника — не запускати під час запису.
import crypto from 'crypto';

const BASE = (process.env.VIDEO_BASE || 'https://med-one.avowiz.com/lab-v2').replace(/\/$/, '');
const API = BASE + '/api/v1/lab';

function deterministicGuid (key) {
  const b = crypto.createHash('md5').update('medlink-lis:' + key, 'utf8').digest();
  const h = x => x.toString(16).padStart(2, '0');
  return [b[3], b[2], b[1], b[0]].map(h).join('') + '-' + [b[5], b[4]].map(h).join('') + '-' + [b[7], b[6]].map(h).join('') + '-' +
    [b[8], b[9]].map(h).join('') + '-' + [...b.subarray(10, 16)].map(h).join('');
}

async function adminToken () {
  const r = await fetch(BASE + '/api/stand/login', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ employeeId: deterministicGuid('hokl:employee:admin') }) });
  if (!r.ok) throw new Error('вхід стенду -> HTTP ' + r.status);
  return (await r.json()).access_token;
}

async function call (method, url, timeoutMs = 10 * 60000) {
  const ctl = new AbortController(); const tm = setTimeout(() => ctl.abort(), timeoutMs);
  try {
    const r = await fetch(API + url, { method, signal: ctl.signal, headers: { authorization: 'Bearer ' + await adminToken(), accept: 'application/json' } });
    const t = await r.text();
    if (!r.ok) throw new Error(`${method} ${url} -> ${r.status} ${t.slice(0, 200)}`);
    return JSON.parse(t);
  } finally { clearTimeout(tm); }
}

const cmd = process.argv[2] || 'prepare';
if (cmd === 'prepare') console.log(JSON.stringify(await call('POST', '/stand-console/prepare'), null, 1));
else if (cmd === 'status') console.log(JSON.stringify(await call('GET', '/stand-console/status'), null, 1));
else { console.error('Команди: prepare | status'); process.exit(1); }
