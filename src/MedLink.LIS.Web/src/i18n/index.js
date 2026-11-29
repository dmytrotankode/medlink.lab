/**
 * Двомовний інтерфейс (uk/en): власний мінімальний модуль перекладу, без сторонніх бібліотек.
 *
 * Каталоги:
 *   locales/uk.json, locales/en.json — ключі виду Розділ.Підрозділ.Назва; виклик t / $t з ключем (модель ML-7441);
 *   uk.json, en.json                 — словник перекладу за українським текстом для tr / $tr і фільтра tr
 *                                       (набори ключів uk.json і en.json мусять збігатися — це перевіряє тест API).
 *
 * Українська — мова за замовчуванням. Вибір мови зберігається в localStorage (щоб перший екран до входу вже був
 * потрібною мовою) і на сервері (особисте налаштування ui.locale, див. services/uiPreferences.js).
 * Реактивність перемикання мови вмикає boot/i18n.js (bindLocaleState); модуль від Vue не залежить.
 */
import ukKeys from './locales/uk.json';
import enKeys from './locales/en.json';
import ukText from './uk.json';
import enText from './en.json';

export const LOCALES = ['uk', 'en'];
export const DEFAULT_LOCALE = 'uk';
const STORAGE_KEY = 'medlink.lis.locale';
const UK = { ...ukText, ...ukKeys };
const EN = { ...enText, ...enKeys };
const DICTS = { uk: UK, en: EN };

function readStored () {
  try {
    const v = window.localStorage.getItem(STORAGE_KEY);
    return LOCALES.includes(v) ? v : DEFAULT_LOCALE;
  } catch (e) {
    return DEFAULT_LOCALE;
  }
}

let state = { locale: readStored() };

/** Підміняє стан мови реактивним об'єктом (Vue.observable з boot/i18n.js), щоб інтерфейс перемальовувався при зміні мови. */
export function bindLocaleState (reactive) {
  reactive.locale = state.locale;
  state = reactive;
}

// український текст → ключ (для tr)
let reverse = null;
function reverseIndex () {
  if (!reverse) {
    reverse = {};
    Object.keys(UK).forEach(k => { if (reverse[UK[k]] === undefined) reverse[UK[k]] = k; });
  }
  return reverse;
}

function format (text, params) {
  if (!params) return text;
  return text.replace(/\{(\w+)\}/g, (match, name) => {
    const value = params[name];
    return value === undefined || value === null ? match : String(value);
  });
}

export function getLocale () { return state.locale; }

/** Переклад за ключем; відсутній ключ → українське значення → сам ключ. Параметри {name} підставляються з params. */
export function t (key, params) {
  const d = DICTS[state.locale] || UK;
  const text = d[key] !== undefined ? d[key] : (UK[key] !== undefined ? UK[key] : key);
  return format(text, params);
}

/** Переклад за українським текстом; невідомий текст повертається без змін. Параметри: {0}/{name} підставляються з params (масив/об'єкт). */
export function tr (text, params) {
  if (!text || typeof text !== 'string') return text;
  let out = text;
  if (state.locale !== DEFAULT_LOCALE) {
    const key = reverseIndex()[text];
    if (key !== undefined && EN[key] !== undefined) out = EN[key];
  }
  return params ? format(out, params) : out;
}

let quasarLangLoader = null;
/** Зареєструвати спосіб перемкнути мову компонентів Quasar (підписи пагінації, діалогів); викликає boot/i18n.js. */
export function setQuasarLangLoader (fn) { quasarLangLoader = fn; }

export function setLocale (locale) {
  const l = LOCALES.includes(locale) ? locale : DEFAULT_LOCALE;
  state.locale = l;
  try { window.localStorage.setItem(STORAGE_KEY, l); } catch (e) { /* сховище недоступне */ }
  if (typeof document !== 'undefined') document.documentElement.setAttribute('lang', l);
  if (quasarLangLoader) quasarLangLoader(l);
  return l;
}

/** Значення заголовка Accept-Language для запитів до API. */
export function acceptLanguage () { return state.locale === 'en' ? 'en,uk;q=0.5' : 'uk'; }

export const dictionaries = DICTS;
