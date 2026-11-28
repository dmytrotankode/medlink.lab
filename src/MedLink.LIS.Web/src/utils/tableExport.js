/**
 * Експорт таблиці так, як її бачить користувач (FR-TND-007): видимі колонки в порядку екрана, рядки після фільтра й сортування.
 * Тіло POST /export/table формує buildExportPayload; запасний CSV у браузері — toCsv (якщо сервер недоступний).
 */

/** Службові колонки без даних (кнопки дій) в експорт не потрапляють. */
export function isExportable (c) {
  if (!c || c.exportable === false) return false;
  if (/^(actions?|menu|more|buttons?)$/i.test(String(c.name))) return false;
  return !!(c.field !== undefined || c.label);
}

function rawValue (col, row) {
  if (col.field === undefined) return row ? row[col.name] : undefined;
  return typeof col.field === 'function' ? col.field(row) : (row ? row[col.field] : undefined);
}

/** Значення клітинки для експорту: числа лишаються числами, відформатовані (col.format) — текстом, як на екрані. */
export function exportCell (col, row) {
  let v = rawValue(col, row);
  if (v === undefined || v === null || v === '') return null;
  if (typeof col.format === 'function' && typeof v !== 'number') {
    try { v = col.format(v, row); } catch (e) { /* лишаємо сире значення */ }
  }
  if (v === undefined || v === null || v === '') return null;
  if (typeof v === 'number') return isFinite(v) ? v : null;
  if (typeof v === 'boolean') return v ? 'так' : 'ні';
  if (v instanceof Date) return v.toISOString();
  if (Array.isArray(v)) return v.map(x => (x && typeof x === 'object' ? JSON.stringify(x) : String(x))).join(', ');
  if (typeof v === 'object') return JSON.stringify(v);
  return String(v);
}

function columnLabel (c) {
  const l = typeof c.label === 'function' ? c.label() : c.label;
  return l === undefined || l === null || l === '' ? String(c.name) : String(l);
}

/** Тіло POST /export/table. */
export function buildExportPayload ({ title, format, columns, rows }) {
  const cols = (columns || []).filter(isExportable);
  const used = new Set();
  const keyed = cols.map((c, i) => {
    let key = String(c.name == null ? 'c' + i : c.name);
    while (used.has(key)) key += '_';
    used.add(key);
    return { col: c, key };
  });
  const body = (rows || []).map(r => {
    const o = {};
    keyed.forEach(({ col, key }) => { o[key] = exportCell(col, r); });
    return o;
  });
  const columnsOut = keyed.map(({ col, key }) => {
    const nonEmpty = body.map(r => r[key]).filter(v => v !== null);
    const out = { key, title: columnLabel(col) };
    if (nonEmpty.length > 0 && nonEmpty.every(v => typeof v === 'number')) out.type = 'number';
    return out;
  });
  return { title: title || 'Таблиця', format: format === 'csv' ? 'csv' : 'xlsx', columns: columnsOut, rows: body };
}

/** Запасний CSV на клієнті: «;», BOM для Excel, захист від формул («=», «+», «-», «@»). */
export function toCsv (payload) {
  const esc = v => {
    if (v === null || v === undefined) return '';
    let s = String(v);
    if (/^[=+\-@]/.test(s) && typeof v !== 'number') s = "'" + s;
    return /[";\r\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s;
  };
  const head = payload.columns.map(c => esc(c.title || c.key)).join(';');
  const lines = payload.rows.map(r => payload.columns.map(c => esc(r[c.key])).join(';'));
  return '﻿' + [head].concat(lines).join('\r\n') + '\r\n';
}

export function safeFileName (title, ext) {
  const t = String(title || 'table').trim().replace(/[^\p{L}\p{N}]+/gu, '-').replace(/^-+|-+$/g, '') || 'table';
  const d = new Date();
  const stamp = `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}`;
  return `${t}-${stamp}.${ext}`;
}
