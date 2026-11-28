/**
 * Boot: двомовний інтерфейс (FR-TND-011) і персональні налаштування вигляду (FR-TND-012).
 * Реєструє $t/$tr/фільтр tr, мову компонентів Quasar і застосовує збережені налаштування до сторінки.
 */
import Quasar from 'quasar';
import I18n, { setQuasarLangLoader, setLocale, getLocale } from '../i18n';
import uiPreferences from '../services/uiPreferences';

export default ({ Vue }) => {
  Vue.use(I18n);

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
