import { tr as _tr } from '@/i18n';
/**
 * Персональні налаштування користувача (FR-TND-012): мова, мова бланків, тема, розмір шрифту, густина таблиць,
 * початкова сторінка. Зберігаються на сервері (GET/PUT /me/preferences/ui.*), тому діють на будь-якому ПК;
 * копія в localStorage лише прискорює перший показ до відповіді сервера.
 * Налаштування екранів (колонки, фільтри, вкладки) лежать в інших ключах /me/preferences (work.*, counter.* …).
 */
import Vue from 'vue';
import labApi from './labApiService';
import { setLocale, getLocale } from '../i18n';

export const PREF_KEYS = {
  locale: 'ui.locale',
  reportLang: 'ui.reportlang',
  theme: 'ui.theme',
  fontSize: 'ui.fontsize',
  density: 'ui.density',
  startPage: 'ui.startpage'
};

export const DEFAULTS = { locale: 'uk', reportLang: 'uk', theme: 'light', fontSize: 'medium', density: 'normal', startPage: 'lab-dashboard' };
const LOCAL_KEY = 'medlink.lis.uiPrefs';

function readLocal () {
  try { return JSON.parse(window.localStorage.getItem(LOCAL_KEY)) || {}; } catch (e) { return {}; }
}
function writeLocal (v) {
  try { window.localStorage.setItem(LOCAL_KEY, JSON.stringify(v)); } catch (e) { /* сховище недоступне */ }
}

export const state = Vue.observable({ ...DEFAULTS, ...readLocal(), locale: getLocale(), loaded: false });

let quasar = null;
export function bindQuasar ($q) { quasar = $q; apply(); }

/** Застосувати налаштування до сторінки: класи на body (густина, шрифт, тема) і темний режим Quasar. */
export function apply () {
  if (typeof document === 'undefined') return;
  const cls = document.body.classList;
  Array.from(cls).filter(c => /^ui-(density|font|theme)-/.test(c)).forEach(c => cls.remove(c));
  cls.add(`ui-density-${state.density}`, `ui-font-${state.fontSize}`, `ui-theme-${state.theme}`);
  if (quasar && quasar.dark) quasar.dark.set(state.theme === 'dark');
}

function remember () {
  writeLocal({ reportLang: state.reportLang, theme: state.theme, fontSize: state.fontSize, density: state.density, startPage: state.startPage });
}

/** Завантажити налаштування з сервера (після входу). Помилка не блокує роботу — діють локальні значення. */
export async function load () {
  try {
    const all = await labApi.myPreferences('ui.');
    Object.keys(PREF_KEYS).forEach(name => {
      const v = all && all[PREF_KEYS[name]];
      if (typeof v === 'string') state[name] = v;
    });
    if (state.locale !== getLocale()) setLocale(state.locale);
    remember();
    apply();
  } catch (e) {
    /* сервер недоступний — лишаються локальні значення */
  } finally {
    state.loaded = true;
  }
  return state;
}

/** Змінити одне налаштування: миттєво в інтерфейсі, потім на сервері. */
export async function set (name, value) {
  if (!PREF_KEYS[name]) throw new Error((_tr('Невідоме налаштування') + ' ') + name);
  state[name] = value;
  if (name === 'locale') setLocale(value);
  remember();
  apply();
  await labApi.setMyPreference(PREF_KEYS[name], value);
}

export default { state, load, set, apply, bindQuasar, PREF_KEYS, DEFAULTS };
