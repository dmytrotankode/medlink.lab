// CITO КДЛ наживо (FR-REG-004): залишок часу до строку видачі й підпис для бейджа (рядок worklist, картка, екран «CITO наживо»).

/** Хвилин до строку (від'ємне — прострочено); null — строку немає. */
export function citoRemainingMinutes (dueAt, now = Date.now()) {
  if (!dueAt) return null;
  const due = new Date(dueAt).getTime();
  if (Number.isNaN(due)) return null;
  return Math.floor((due - now) / 60000);
}

/** Підпис і колір бейджа: «CITO · 12 хв», «CITO · прострочено 5 хв»; < 10 хв — попередження. */
export function citoBadge (dueAt, now = Date.now(), overdue = false) {
  const m = citoRemainingMinutes(dueAt, now);
  if (m === null) return { label: 'CITO', color: 'deep-orange-6', overdue: false };
  if (overdue || m < 0) return { label: `CITO · прострочено ${Math.max(0, -m)} хв`, color: 'negative', overdue: true };
  return { label: `CITO · ${m} хв`, color: m < 10 ? 'orange-9' : 'deep-orange-6', overdue: false };
}
