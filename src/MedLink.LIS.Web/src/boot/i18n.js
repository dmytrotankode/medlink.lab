/**
 * Boot: двомовний інтерфейс і персональні налаштування вигляду.
 * Реєструє $t (ключі locales/*.json), $tr і фільтр tr (переклад за українським текстом), $locale,
 * мову компонентів Quasar і застосовує збережені налаштування до сторінки.
 */
import Quasar from 'quasar';
import { t, tr, setQuasarLangLoader, setLocale, getLocale, bindLocaleState } from '../i18n';
import uiPreferences from '../services/uiPreferences';

export default ({ Vue }) => {
  const state = Vue.observable({ locale: getLocale() });
  bindLocaleState(state);
  Vue.prototype.$t = t;
  Vue.prototype.$tr = tr;
  Object.defineProperty(Vue.prototype, '$locale', { get () { return state.locale; } });
  Vue.filter('tr', tr);

  // Підписи компонентів Quasar (пагінація таблиць, діалоги): українська вбудована, англійська підвантажується
  setQuasarLangLoader(locale => {
    if (locale === 'en') {
      import('quasar/lang/en-us').then(m => Quasar.lang.set(m.default || m));
    } else {
      import('quasar/lang/uk').then(m => Quasar.lang.set(m.default || m));
    }
  });

  setLocale(getLocale());
  uiPreferences.bindQuasar(Vue.prototype.$q);
  uiPreferences.apply();
};
