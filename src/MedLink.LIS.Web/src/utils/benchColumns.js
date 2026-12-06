// Колонки таблиці показників направлення (рішення 4.5): без горизонтальної прокрутки від 1200 px.
// Колонки зникають у порядку П5 → П4 → П3 → П2 «Джерело» стає іконкою; вирішує ширина контейнера, а не екрана.

export const BENCH_COLUMNS = [
  { name: 'select', priority: 1, width: 32 },
  { name: 'test', priority: 1, width: 240 },
  { name: 'result', priority: 1, width: 130 },
  { name: 'unit', priority: 1, width: 80 },
  { name: 'norm', priority: 2, width: 100 },
  { name: 'source', priority: 2, width: 120 },
  { name: 'prev', priority: 3, width: 120 },
  { name: 'time', priority: 4, width: 64 },
  { name: 'status', priority: 1, width: 150 },
  { name: 'menu', priority: 1, width: 40 }
];

/** Мінімальна ширина таблиці для набору колонок */
export function widthOf (names) {
  return BENCH_COLUMNS.filter(c => names.includes(c.name)).reduce((s, c) => s + c.width, 0);
}

/**
 * Набір видимих колонок для ширини контейнера.
 * optional — колонки, які користувач увімкнув у «Колонки» (з П2–П4); undefined — усі за шириною.
 * Повертає { columns, sourceIcon } — sourceIcon: «Джерело» показується іконкою в колонці результату.
 */
export function columnsForWidth (width, optional) {
  const wanted = BENCH_COLUMNS.filter(c => c.priority === 1 || !optional || optional.includes(c.name)).map(c => c.name);
  let cols = wanted.slice();
  for (const drop of ['time', 'prev', 'norm', 'source']) {
    if (widthOf(cols) <= width) break;
    cols = cols.filter(c => c !== drop);
  }
  return { columns: cols, sourceIcon: wanted.includes('source') && !cols.includes('source') };
}
