// Особисті налаштування робочого столу й верифікації (рішення 4.2): me/preferences/bench.layout і verify.layout.
// Значення — об'єкт JSON; невідомі або хибні поля замінюються типовими, запис — з дебаунсом.

export const BENCH_KEY = 'bench.layout';
export const VERIFY_KEY = 'verify.layout';

export const BENCH_MODES = ['md', 'acc', 'tests'];
export const VERIFY_MODES = ['md', 'tests'];

export const BENCH_DEFAULTS = {
  mode: 'md',
  splitter: 340,
  columns: ['norm', 'source', 'prev', 'time'],
  order: 'attention',
  queueNumber: 'order',
  startFilter: 'todo',
  enterMoves: 'nextEmpty',
  sound: true
};

const pick = (v, allowed, dflt) => (allowed.includes(v) ? v : dflt);

export function normalizePrefs (value, kind) {
  const v = value && typeof value === 'object' && !Array.isArray(value) ? value : {};
  const modes = kind === 'verify' ? VERIFY_MODES : BENCH_MODES;
  const splitter = Number(v.splitter);
  return {
    mode: pick(v.mode, modes, 'md'),
    splitter: Number.isFinite(splitter) ? Math.min(480, Math.max(260, Math.round(splitter))) : BENCH_DEFAULTS.splitter,
    columns: Array.isArray(v.columns) ? v.columns.filter(c => ['norm', 'source', 'prev', 'time'].includes(c)) : BENCH_DEFAULTS.columns.slice(),
    order: pick(v.order, ['attention', 'form'], BENCH_DEFAULTS.order),
    queueNumber: pick(v.queueNumber, ['journal', 'order'], BENCH_DEFAULTS.queueNumber),
    startFilter: pick(v.startFilter, ['todo', 'all', 'last'], BENCH_DEFAULTS.startFilter),
    enterMoves: pick(v.enterMoves, ['nextEmpty', 'nextRow'], BENCH_DEFAULTS.enterMoves),
    sound: v.sound === undefined ? BENCH_DEFAULTS.sound : !!v.sound
  };
}

/** Завантажує налаштування; помилка мережі — типові значення (робота не блокується) */
export async function loadPrefs (api, kind) {
  const key = kind === 'verify' ? VERIFY_KEY : BENCH_KEY;
  try {
    const r = await api.myPreference(key);
    return normalizePrefs(r && r.value, kind);
  } catch (e) { return normalizePrefs(null, kind); }
}

/** Повертає функцію save(prefs), що пише не частіше ніж раз на delay мс (останнє значення виграє) */
export function debouncedSaver (api, kind, delay, timers) {
  const key = kind === 'verify' ? VERIFY_KEY : BENCH_KEY;
  const t = timers || { set: setTimeout, clear: clearTimeout };
  let handle = null;
  return function save (prefs) {
    if (handle) t.clear(handle);
    handle = t.set(() => { handle = null; Promise.resolve(api.setMyPreference(key, normalizePrefs(prefs, kind))).catch(() => {}); }, delay === undefined ? 1000 : delay);
  };
}
