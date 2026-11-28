// Напрямок відхилення береться з прапорця результату або, якщо його немає, зі значення відносно меж норми;
// колір точки (red/yellow) лише визначає ступінь (критично чи ні), але не напрямок.
export function pointFlag (p) {
  const v = Number(p.value);
  const lo = p.normLow === null || p.normLow === undefined || p.normLow === '' ? NaN : Number(p.normLow);
  const hi = p.normHigh === null || p.normHigh === undefined || p.normHigh === '' ? NaN : Number(p.normHigh);
  const f = String(p.flag || '').toUpperCase();
  let dir = null;
  if (f === 'LOW' || f === 'CRIT_LOW') dir = 'LOW';
  else if (f === 'HIGH' || f === 'CRIT_HIGH') dir = 'HIGH';
  else if (Number.isFinite(v)) {
    if (Number.isFinite(lo) && v < lo) dir = 'LOW';
    else if (Number.isFinite(hi) && v > hi) dir = 'HIGH';
  }
  if (!dir) return p.color === 'red' || p.color === 'yellow' ? (p.flag || 'ABNORMAL') : p.flag;
  return p.color === 'red' || f.startsWith('CRIT') ? `CRIT_${dir}` : dir;
}
