// Чиста логіка робочого столу (FR-WS-015/016/018, FR-WRK-009): групування за направленням, «Ввести по черзі»,
// перехід Tab до наступного показника без результату, серіалізація вибраного режиму й фільтрів (me/preferences).
const CLOSED = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED'];
export const hasRowValue = r => !(r.value === null || r.value === undefined || r.value === '');

/** Групи за направленням: термінові — першими, далі в порядку черги; усередині — порядок черги */
export function groupRowsByOrder (rows) {
  const map = new Map();
  rows.forEach(r => {
    const key = r.orderId || `none:${r.orderNumber || ''}`;
    let g = map.get(key);
    if (!g) { g = { key, orderId: r.orderId, orderNumber: r.orderNumber, patientName: r.patientName, patientAgeGender: r.patientAgeGender, isCito: false, rows: [], resulted: 0, verified: 0, critical: 0 }; map.set(key, g); }
    g.rows.push(r);
    if (r.isCito) g.isCito = true;
    if (hasRowValue(r)) g.resulted++;
    if (r.status === 'VERIFIED' || r.status === 'AUTO_VERIFIED') g.verified++;
    if (r.flag === 'CRIT_LOW' || r.flag === 'CRIT_HIGH') g.critical++;
  });
  const list = Array.from(map.values());
  return list.filter(g => g.isCito).concat(list.filter(g => !g.isCito));
}

/** FR-WS-016: перший показник групи, що чекає результату й доступний для введення */
export function firstEditableRow (group, blockReason) {
  return group.rows.find(r => !CLOSED.includes(r.status) && !hasRowValue(r) && !(blockReason && blockReason(r))) || null;
}

/** FR-WS-016/018: Tab — наступний після поточного показник без результату (відкритий для введення) */
export function nextEmptyRow (rows, currentId, blockReason) {
  const idx = rows.findIndex(r => r.orderTestId === currentId);
  return rows.slice(idx + 1).find(r => !CLOSED.includes(r.status) && !(blockReason && blockReason(r))) || null;
}

const MODES = ['tests', 'orders'];
const FILTER_KEYS = ['search', 'status', 'analyzerId', 'flag', 'cito', 'sectionId', 'profileId'];

/** FR-WRK-009: що запам'ятовується для користувача (без orderId/testCode — це разові переходи) */
export function serializeView (mode, filters) {
  const f = {};
  FILTER_KEYS.forEach(k => { const v = (filters || {})[k]; if (v !== null && v !== undefined && v !== '' && v !== false && !(Array.isArray(v) && !v.length)) f[k] = v; });
  return { mode: MODES.includes(mode) ? mode : 'tests', filters: f };
}

export function parseView (value) {
  const v = value && typeof value === 'object' ? value : {};
  const filters = {};
  FILTER_KEYS.forEach(k => { if (v.filters && v.filters[k] !== undefined && v.filters[k] !== null) filters[k] = v.filters[k]; });
  // статус — кілька значень одночасно; раніше зберігався рядком
  if (typeof filters.status === 'string') filters.status = filters.status.split(',').filter(Boolean);
  return { mode: MODES.includes(v.mode) ? v.mode : 'tests', filters };
}

/** Поля, що ідентифікують рядок і не повинні зникати, якщо відповідь збереження їх не містить (напр. «№ журналу») */
const STICKY_KEYS = ['journalNumber', 'barcode', 'orderNumber', 'orderId', 'patientName', 'patientAgeGender', 'labSectionId', 'labSectionName', 'profileId', 'profileName', 'analyzerId', 'analyzerName'];

/** Зливає відповідь збереження в рядок черги, не затираючи ідентифікаційні поля порожніми значеннями */
export function mergeSavedRow (row, result) {
  const merged = { ...row, ...result };
  STICKY_KEYS.forEach(k => {
    if ((result[k] === null || result[k] === undefined || result[k] === '') && row[k] !== null && row[k] !== undefined && row[k] !== '') merged[k] = row[k];
  });
  return merged;
}

/** Верифікація (рішення 4.6, Alt+N): наступний після поточного показник з результатом, не переглянутий лікарем (reviewed[id]) */
export function nextUnreviewedRow (rows, currentId, reviewed) {
  const idx = rows.findIndex(r => r.orderTestId === currentId);
  const seen = reviewed || {};
  return rows.slice(idx + 1).find(r => !CLOSED.includes(r.status) && hasRowValue(r) && !seen[r.orderTestId]) || null;
}
