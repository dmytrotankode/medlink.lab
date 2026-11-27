// Лічильник лейкоцитарної формули / мієлограми (FR-TL-008, FR-TL-009): та сама логіка, що DifferentialCounter на сервері (CountingService.cs).
// Події: TICK, FIFTY (кожні 50), DONE (ціль), LOCKED, UNDO, NOTHING_TO_UNDO, UNKNOWN_KEY, FINISH.
export function createCounter (cells, target, layout) {
  const byCode = {};
  const keys = {};
  cells.forEach(c => { byCode[c.code.toUpperCase()] = c; keys[c.code.toUpperCase()] = c.key; });
  Object.keys(layout || {}).forEach(k => {
    const code = String(layout[k]).toUpperCase();
    Object.keys(keys).forEach(o => { if (keys[o] === k && o !== code) keys[o] = ''; });
    keys[code] = k;
  });
  const byKey = {};
  Object.keys(keys).forEach(code => { if (keys[code]) byKey[keys[code]] = byCode[code]; });
  const counts = {};
  Object.keys(byCode).forEach(c => { counts[c] = 0; });
  const history = [];
  const state = { target, counts, events: [], lastChanged: null, finished: false };
  const total = () => Object.keys(byCode).filter(c => !byCode[c].excludedFromTotal).reduce((a, c) => a + counts[c], 0);
  const emit = e => { state.events.push(e); return e; };
  return {
    state,
    total,
    locked: () => total() >= target,
    percent: code => { const t = total(); return t === 0 ? 0 : counts[code.toUpperCase()] * 100 / t; },
    press (key) {
      if (key === 'Backspace') {
        if (!history.length) return emit('NOTHING_TO_UNDO');
        const code = history.pop(); counts[code]--; state.lastChanged = code; return emit('UNDO');
      }
      if (key === 'Enter') { state.finished = true; return emit('FINISH'); }
      const cell = byKey[key];
      if (!cell) return emit('UNKNOWN_KEY');
      if (total() >= target) return emit('LOCKED');
      const code = cell.code.toUpperCase();
      counts[code]++; history.push(code); state.lastChanged = code;
      if (cell.excludedFromTotal) return emit('TICK');
      const t = total();
      if (t >= target) return emit('DONE');
      return emit(t % 50 === 0 ? 'FIFTY' : 'TICK');
    }
  };
}

/** Звуки: короткий сигнал на клітину, інший кожні 50, довгий при досягненні цілі (WebAudio; без звуку, якщо недоступний). */
export function playSignal (event, ctxFactory) {
  const spec = { TICK: [880, 0.03], FIFTY: [1320, 0.12], DONE: [660, 0.45], LOCKED: [220, 0.15], UNKNOWN_KEY: [180, 0.05] }[event];
  if (!spec) return false;
  try {
    const Ctx = ctxFactory || (typeof window !== 'undefined' ? (window.AudioContext || window.webkitAudioContext) : null);
    if (!Ctx) return false;
    const ctx = new Ctx();
    const osc = ctx.createOscillator(); const gain = ctx.createGain();
    osc.frequency.value = spec[0]; gain.gain.value = 0.08;
    osc.connect(gain); gain.connect(ctx.destination); osc.start(); osc.stop(ctx.currentTime + spec[1]);
    return true;
  } catch (e) { return false; }
}
