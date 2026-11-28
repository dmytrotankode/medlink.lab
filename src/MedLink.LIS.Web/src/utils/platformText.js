// Тексти екранів пакета «Платформа»: підстановка {0}, {1} … у українські рядки. Двомовність (uk/en) — окремий пакет, тож тут лише форматування;
// коли з'явиться i18n-сервіс, цей файл замінюється реекспортом його tr().
export function tr (text, params) {
  if (!text || typeof text !== 'string') return text;
  return params ? text.replace(/\{(\d+)\}/g, (m, i) => (params[i] === undefined || params[i] === null ? '' : String(params[i]))) : text;
}
