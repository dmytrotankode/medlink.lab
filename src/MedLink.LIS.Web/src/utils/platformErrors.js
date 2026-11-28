/**
 * Журнал останніх помилок сторінки для форми «Звернення до підтримки» (FR-TND-036): останні 8 помилок додаються до звернення.
 * Встановлюється при відкритті форми (installErrorLog(Vue)); десктопний клієнт і облік вкладок (X-Session-Id) у пакет «Платформа» не входять.
 */

// ---------- журнал останніх помилок ----------
const MAX_ERRORS = 8;
const errors = [];

function remember (message, source) {
  if (!message) return;
  errors.push(`${new Date().toISOString()} ${String(message).slice(0, 300)}${source ? ` (${source})` : ''}`);
  if (errors.length > MAX_ERRORS) errors.shift();
}

export function recentErrors () {
  return errors.slice().join('\n');
}

export function installErrorLog (Vue) {
  if (typeof window === 'undefined' || window.__lisErrorLogInstalled) return;
  window.__lisErrorLogInstalled = true;
  window.addEventListener('error', e => remember(e.message, e.filename ? `${e.filename}:${e.lineno}` : ''));
  window.addEventListener('unhandledrejection', e => remember(e.reason && (e.reason.message || e.reason), 'promise'));
  const previous = Vue.config.errorHandler;
  Vue.config.errorHandler = (err, vm, info) => {
    remember(err && err.message, info);
    if (previous) previous(err, vm, info);
    else console.error(err); // eslint-disable-line no-console
  };
}
