/**
 * Двомовний інтерфейс (FR-TND-011): мінімальний i18n-сервіс для Vue 2 (vue-i18n у залежностях немає).
 * Словники — i18n/uk.json та i18n/en.json (плоскі «ключ → текст», набори ключів мусять збігатися — це перевіряє тест API).
 *
 *   $t('menu.orders')            — переклад за ключем; параметри {name}: $t('x', { name: 'A' })
 *   $tr('Реєстрація направлень') — переклад за українським текстом (зворотний пошук у словнику); тексти без запису лишаються як є
 *   {{ text | tr }}              — те саме фільтром
 *
 * Українська — мова за замовчуванням: без запису в словнику показується вихідний (український) текст.
 * Вибір мови зберігається в localStorage (щоб перший екран до входу вже був потрібною мовою) і на сервері
 * (особисте налаштування ui.locale, див. services/uiPreferences.js).
 */
import Vue from 'vue';
import uk from './uk.json';
import en from './en.json';

export const LOCALES = ['uk', 'en'];
export const DEFAULT_LOCALE = 'uk';
const STORAGE_KEY = 'medlink.lis.locale';
const DICTS = { uk, en };

function readStored () {
  try {
    const v = window.localStorage.getItem(STORAGE_KEY);
    return LOCALES.includes(v) ? v : DEFAULT_LOCALE;
  } catch (e) {
    return DEFAULT_LOCALE;
  }
}

const state = Vue.observable({ locale: readStored() });

// український текст → ключ (для $tr)
let reverse = null;
function reverseIndex () {
  if (!reverse) {
    reverse = {};
    Object.keys(uk).forEach(k => { if (reverse[uk[k]] === undefined) reverse[uk[k]] = k; });
  }
  return reverse;
}

function format (text, params) {
  if (!params) return text;
  return text.replace(/\{(\w+)\}/g, (m, name) => (params[name] !== undefined ? String(params[name]) : m));
}

export function getLocale () { return state.locale; }

/** Переклад за ключем; відсутній ключ → українське значення → сам ключ. */
export function t (key, params) {
  const d = DICTS[state.locale] || uk;
  const text = d[key] !== undefined ? d[key] : (uk[key] !== undefined ? uk[key] : key);
  return format(text, params);
}

/** Переклад за українським текстом; невідомий текст повертається без змін. Параметри: {0}/{name} підставляються з params (масив/об'єкт). */
export function tr (text, params) {
  if (!text || typeof text !== 'string') return text;
  let out = text;
  if (state.locale !== DEFAULT_LOCALE) {
    const key = reverseIndex()[text];
    if (key !== undefined && en[key] !== undefined) out = en[key];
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

export default {
  install (VueCtor) {
    VueCtor.prototype.$t = t;
    VueCtor.prototype.$tr = tr;
    Object.defineProperty(VueCtor.prototype, '$locale', { get () { return state.locale; } });
    VueCtor.filter('tr', tr);
  }
};
