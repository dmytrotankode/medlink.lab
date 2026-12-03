// Людські назви замість службових кодів на екранах (правило B1): показники, профілі, посіви.
// Чисті функції без залежностей — їх перевіряє тест tests/MedLink.LIS.Tests/Ui/DisplayNamesTests.cs (через node).

/** Службовий код (PROF_CBC, NEUT_PCT, BLOOD_ABO, HEX_IFCC, CRIT_HIGH…): латиниця у верхньому регістрі з підкресленням. */
export const INTERNAL_CODE = /^[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+$/;

export function isInternalCode (value) { return INTERNAL_CODE.test(String(value == null ? '' : value).trim()); }

/** Мапа код → назва з довідника [{ code, name }]. */
export function nameMap (items) {
  const map = {};
  (items || []).forEach(x => { if (x && x.code && x.name && !map[x.code]) map[x.code] = x.name; });
  return map;
}

/** Назва за кодом; якщо назви немає — сам код (краще, ніж порожньо). */
export function nameOf (map, code) {
  if (code == null || code === '') return '';
  return (map && map[code]) || String(code);
}

/** Назва показника рядка: testName / name з API або назва з довідника за testCode / code. */
export function testLabel (row, map) {
  if (!row) return '';
  return row.testName || row.name || nameOf(map, row.testCode || row.code);
}

/**
 * Текст «КОД Назва; КОД2 Назва2» (журнали реєстрації, акти) → лише назви.
 * Код без назви підставляється з довідника; текст, що не починається з коду, лишається як є.
 */
export function testsTextLabel (text, map) {
  return String(text || '').split(';').map(x => x.trim()).filter(Boolean).map(x => {
    const m = /^([A-Z][A-Z0-9_.-]*)(?:\s+(.+))?$/.exec(x);
    if (!m) return x;
    if (m[2] && !/^[A-Z0-9_.-]+$/.test(m[2])) return m[2];
    return nameOf(map, m[1]);
  }).join('; ');
}

/**
 * Варіанти методики для вибору: підпис — назва з довідника методик; поточна методика рядка, якої немає в довіднику,
 * додається з назвою від сервера (row.methodName), щоб у полі не з'являвся код.
 */
export function methodOptionsOf (methodTypes, row) {
  const options = (methodTypes || []).filter(m => m && m.code).map(m => ({ value: m.code, label: m.name || m.code }));
  const current = row && row.methodCode;
  if (current && !options.some(o => o.value === current) && row.methodName) options.unshift({ value: current, label: row.methodName });
  return options;
}

/** Прапорці результату кодом у тексті («[CRIT_HIGH]») → словами через переданий підпис (flagMeta(code).label). */
export function flagCodesToText (text, flagLabel) {
  return String(text || '').replace(/\[(CRIT_HIGH|CRIT_LOW|HIGH|LOW|ABNORMAL)\]/g, (all, code) => '[' + ((flagLabel && flagLabel(code)) || code) + ']');
}

/** Номер посіву в заголовку: номер замовлення або штрихкод проби — ніколи службовий ідентифікатор. */
export function cultureRef (culture) {
  return (culture && (culture.orderNumber || culture.barcode)) || '';
}

/** Рядки антибіотикограми ізоляту (поле API — susceptibilities), за групою та назвою антибіотика. */
export function suscRows (isolate) {
  const rows = (isolate && (isolate.susceptibilities || isolate.susceptibility)) || [];
  return rows.slice().sort((a, b) => String(a.group || '').localeCompare(String(b.group || '')) || String(a.antibioticName || '').localeCompare(String(b.antibioticName || '')));
}
