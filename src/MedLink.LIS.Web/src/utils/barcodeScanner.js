// Розпізнавання сканера штрихкодів на робочому столі (рішення 4.6): сканер — це «клавіатура», що набирає дуже швидко.
// Режим SPEED: символи з інтервалом < maxInterval мс, довжина ≥ minLength, завершення Enter або Tab.
// Режим PREFIX: сканер налаштовано на клавішу-префікс (напр. F13); все, що набрано після неї до Enter/Tab, — штрихкод.
// Модуль без DOM: на вхід — об'єкти keydown ({ key, code, ctrlKey, altKey, metaKey }) і час; на вихід — рішення.

export const SCANNER_MODES = ['speed', 'prefix'];
export const SCANNER_STORAGE_KEY = 'bench.scanner';
export const SCANNER_DEFAULTS = { mode: 'speed', prefixCode: 'F13', minLength: 6, maxInterval: 35 };

/** Налаштування сканера зберігаються на робочій станції (localStorage), а не в профілі користувача */
export function loadScannerSettings (storage) {
  try {
    const s = storage || (typeof window !== 'undefined' ? window.localStorage : null);
    const raw = s ? s.getItem(SCANNER_STORAGE_KEY) : null;
    const v = raw ? JSON.parse(raw) : {};
    return normalizeScannerSettings(v);
  } catch (e) { return { ...SCANNER_DEFAULTS }; }
}

export function saveScannerSettings (settings, storage) {
  try {
    const s = storage || (typeof window !== 'undefined' ? window.localStorage : null);
    if (s) s.setItem(SCANNER_STORAGE_KEY, JSON.stringify(normalizeScannerSettings(settings)));
  } catch (e) { /* сховище недоступне — налаштування діє до перезавантаження */ }
}

export function normalizeScannerSettings (v) {
  const o = v && typeof v === 'object' ? v : {};
  return {
    mode: SCANNER_MODES.includes(o.mode) ? o.mode : SCANNER_DEFAULTS.mode,
    prefixCode: typeof o.prefixCode === 'string' && o.prefixCode ? o.prefixCode : SCANNER_DEFAULTS.prefixCode,
    minLength: Number.isInteger(o.minLength) && o.minLength >= 3 ? o.minLength : SCANNER_DEFAULTS.minLength,
    maxInterval: Number.isFinite(o.maxInterval) && o.maxInterval >= 10 && o.maxInterval <= 200 ? o.maxInterval : SCANNER_DEFAULTS.maxInterval
  };
}

const isPrintable = e => typeof e.key === 'string' && e.key.length === 1 && !e.ctrlKey && !e.altKey && !e.metaKey;
const isTerminator = e => e.key === 'Enter' || e.key === 'Tab' || e.code === 'Enter' || e.code === 'NumpadEnter' || e.code === 'Tab';

/**
 * Створює розпізнавач. feed(event, now) повертає:
 *  - { type: 'scan', code, typed } — розпізнано штрихкод; typed — скільки символів сканер встиг набрати в поле (їх треба прибрати);
 *  - { type: 'capture' } — символ належить скануванню (у режимі PREFIX — поглинути подію);
 *  - null — звичайне натискання людини.
 */
export function createScanner (options) {
  const cfg = normalizeScannerSettings(options);
  let buf = '';
  let last = 0;
  let armed = false; // PREFIX: після клавіші-префікса
  let typed = 0;

  function reset () { buf = ''; typed = 0; armed = false; }

  function feed (e, now) {
    const t = typeof now === 'number' ? now : Date.now();
    if (cfg.mode === 'prefix') {
      if (e.code === cfg.prefixCode || e.key === cfg.prefixCode) { reset(); armed = true; last = t; return { type: 'capture' }; }
      if (!armed) return null;
      if (t - last > 1000) { reset(); return null; } // префікс «завис» — це вже людина
      last = t;
      if (isTerminator(e)) {
        const code = buf; reset();
        return code.length ? { type: 'scan', code, typed: 0 } : null;
      }
      if (isPrintable(e)) { buf += e.key; return { type: 'capture' }; }
      return { type: 'capture' };
    }
    // SPEED
    const gap = t - last;
    last = t;
    if (isTerminator(e)) {
      const code = buf; const n = typed;
      const ok = code.length >= cfg.minLength && gap < cfg.maxInterval * 3;
      reset();
      return ok ? { type: 'scan', code, typed: n } : null;
    }
    if (!isPrintable(e)) { reset(); return null; }
    if (buf.length && gap >= cfg.maxInterval) { buf = ''; typed = 0; }
    buf += e.key; typed++;
    return null;
  }

  return { feed, reset, settings: cfg };
}

/** Прибирає з тексту поля символи, які набрав сканер (останні n символів, якщо вони збігаються з початком коду) */
export function stripScanned (fieldValue, code, n) {
  const s = fieldValue === null || fieldValue === undefined ? '' : String(fieldValue);
  if (!n) return s;
  const tail = s.slice(-n);
  return code.startsWith(tail) || tail === code.slice(0, n) ? s.slice(0, s.length - n) : s;
}
