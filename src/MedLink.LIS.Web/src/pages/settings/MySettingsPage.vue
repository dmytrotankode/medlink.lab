<template>
  <div class="my-settings-page" data-testid="mySettingsPage">
    <page-header :title="$t('settings.title')" icon="tune" :subtitle="$t('settings.subtitle')" />

    <div class="row q-col-gutter-md">
      <div class="col-12 col-md-6">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ $t('settings.interface') }}</span></div>
          <div class="q-pa-md q-gutter-md">
            <div>
              <div class="text-subtitle2">{{ $t('settings.language') }}</div>
              <div class="text-caption text-grey-7 q-mb-xs">{{ $t('settings.languageHint') }}</div>
              <q-btn-toggle v-model="locale" unelevated no-caps toggle-color="primary" :options="localeOptions" data-testid="prefLocale" data-guide-id="mysettings-locale" />
            </div>

            <div>
              <div class="text-subtitle2">{{ $t('settings.reportLanguage') }}</div>
              <div class="text-caption text-grey-7 q-mb-xs">{{ $t('settings.reportLanguageHint') }}</div>
              <q-btn-toggle v-model="reportLang" unelevated no-caps toggle-color="primary" :options="reportLangOptions" data-testid="prefReportLang" data-guide-id="mysettings-report-lang" />
            </div>

            <div>
              <div class="text-subtitle2">{{ $t('settings.theme') }}</div>
              <q-btn-toggle v-model="theme" unelevated no-caps toggle-color="primary" :options="themeOptions" data-testid="prefTheme" data-guide-id="mysettings-theme" />
            </div>

            <div>
              <div class="text-subtitle2">{{ $t('settings.fontSize') }}</div>
              <q-btn-toggle v-model="fontSize" unelevated no-caps toggle-color="primary" :options="fontOptions" data-testid="prefFontSize" data-guide-id="mysettings-font-size" />
            </div>

            <div>
              <div class="text-subtitle2">{{ $t('settings.density') }}</div>
              <q-btn-toggle v-model="density" unelevated no-caps toggle-color="primary" :options="densityOptions" data-testid="prefDensity" data-guide-id="mysettings-density" />
            </div>

            <div>
              <div class="text-subtitle2">{{ $t('settings.startPage') }}</div>
              <div class="text-caption text-grey-7 q-mb-xs">{{ $t('settings.startPageHint') }}</div>
              <q-select v-model="startPage" dense outlined emit-value map-options :options="startPageOptions" style="max-width: 360px" data-testid="prefStartPage" data-guide-id="mysettings-start-page" />
            </div>
          </div>
        </div>
      </div>

      <div class="col-12 col-md-6">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ $t('settings.savedViews') }}</span></div>
          <div class="q-pa-md">
            <div class="text-caption text-grey-7 q-mb-sm">{{ $t('settings.savedViewsHint') }}</div>
            <loading-block v-if="loading" />
            <empty-state v-else-if="!views.length" :title="$t('settings.noSavedViews')" />
            <q-list v-else separator dense data-testid="savedViews" data-guide-id="mysettings-saved-views">
              <q-item v-for="v in views" :key="v.key">
                <q-item-section>
                  <q-item-label>{{ v.label }}</q-item-label>
                </q-item-section>
                <q-item-section side>
                  <q-btn flat dense round icon="restart_alt" color="negative" :aria-label="$t('common.reset')" data-guide-id="mysettings-reset" @click="askReset(v)">
                    <q-tooltip>{{ $t('common.reset') }}</q-tooltip>
                  </q-btn>
                </q-item-section>
              </q-item>
            </q-list>
          </div>
        </div>
      </div>
    </div>

    <confirm-dialog v-model="resetDialog" :title="$t('common.confirmation')" :message="$t('settings.resetConfirm')" color="negative" @confirm="doReset" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import labApi from '../../services/labApiService';
import uiPreferences from '../../services/uiPreferences';
import { routeAllowed } from '../../utils/menuAccess';

// Сторінки, які можна зробити початковими (назви маршрутів; ховаються, якщо екран недоступний ролі)
const START_PAGES = [
  ['lab-dashboard', _tr('Дашборд')], ['lab-orders', _tr('Реєстрація направлень')], ['lab-referrals', _tr('Журнал направлень')],
  ['lab-work', _tr('Робота за направленнями')], ['lab-workstation', _tr('Робочий стіл лаборанта')], ['lab-validation', _tr('Валідація та критичні значення')],
  ['lab-phlebotomy', _tr('Пункт забору')], ['lab-queue', _tr('Електронна черга')], ['lab-qc', _tr('Контроль якості')], ['lab-reports', _tr('Звіти лабораторії')]
];

// Збережені вигляди: людська назва за ключем налаштування (службовий ключ на екрані не показується)
const SAVED_VIEWS = [
  ['work.view', _tr('Робочий стіл лаборанта: вигляд і фільтри')],
  ['counter.last', _tr('Лічильник лейкоцитарної формули: останній шаблон')],
  ['counter.layout.', _tr('Лічильник лейкоцитарної формули: розкладка клавіш')],
  ['work.', _tr('Робочий стіл лаборанта')],
  ['orders.', _tr('Реєстрація направлень')],
  ['matrix.', _tr('Матриця призначень')]
];
const viewLabel = key => (SAVED_VIEWS.find(([prefix]) => key === prefix || key.startsWith(prefix)) || [null, _tr('Збережений вигляд')])[1];

export default {
  name: 'MySettingsPage',
  data () {
    return { loading: false, prefs: {}, resetDialog: false, resetKey: null };
  },
  computed: {
    prefState () { return uiPreferences.state; },
    locale: {
      get () { return this.prefState.locale; },
      set (v) { this.save('locale', v); }
    },
    reportLang: {
      get () { return this.prefState.reportLang; },
      set (v) { this.save('reportLang', v); }
    },
    theme: {
      get () { return this.prefState.theme; },
      set (v) { this.save('theme', v); }
    },
    fontSize: {
      get () { return this.prefState.fontSize; },
      set (v) { this.save('fontSize', v); }
    },
    density: {
      get () { return this.prefState.density; },
      set (v) { this.save('density', v); }
    },
    startPage: {
      get () { return this.prefState.startPage; },
      set (v) { this.save('startPage', v); }
    },
    localeOptions () { return [{ label: this.$t('header.languageUk'), value: 'uk' }, { label: this.$t('header.languageEn'), value: 'en' }]; },
    reportLangOptions () {
      return [{ label: this.$t('header.languageUk'), value: 'uk' }, { label: this.$t('settings.reportEn'), value: 'en' }, { label: this.$t('settings.reportBoth'), value: 'both' }];
    },
    themeOptions () {
      return [{ label: this.$t('settings.themeLight'), value: 'light' }, { label: this.$t('settings.themeDark'), value: 'dark' }, { label: this.$t('settings.themeContrast'), value: 'contrast' }];
    },
    fontOptions () {
      return [{ label: this.$t('settings.fontSmall'), value: 'small' }, { label: this.$t('settings.fontMedium'), value: 'medium' }, { label: this.$t('settings.fontLarge'), value: 'large' }];
    },
    densityOptions () {
      return [{ label: this.$t('settings.densityCompact'), value: 'compact' }, { label: this.$t('settings.densityNormal'), value: 'normal' }, { label: this.$t('settings.densityComfortable'), value: 'comfortable' }];
    },
    startPageOptions () {
      const rights = this.$store.state.context.rights;
      const modules = this.$store.getters['context/modules'];
      return START_PAGES.filter(([name]) => routeAllowed(name, rights, modules)).map(([value, label]) => ({ value, label: this.$tr(label) }));
    },
    views () {
      return Object.keys(this.prefs)
        .filter(k => !k.startsWith('ui.'))
        .sort()
        .map(key => ({ key, label: this.$tr(viewLabel(key)) }));
    }
  },
  created () { this.load(); },
  methods: {
    async load () {
      this.loading = true;
      try {
        this.prefs = (await labApi.myPreferences()) || {};
      } catch (e) {
        this.$q.notify({ type: 'negative', message: this.$t('settings.loadError') });
      } finally {
        this.loading = false;
      }
    },
    async save (name, value) {
      try {
        await uiPreferences.set(name, value);
        this.$q.notify({ type: 'positive', message: this.$t('settings.saved'), timeout: 1200 });
      } catch (e) {
        this.$q.notify({ type: 'negative', message: this.$t('settings.saveError') });
      }
    },
    askReset (v) { this.resetKey = v.key; this.resetDialog = true; },
    async doReset () {
      try {
        await labApi.deleteMyPreference(this.resetKey);
        this.$delete(this.prefs, this.resetKey);
      } catch (e) {
        this.$q.notify({ type: 'negative', message: this.$t('settings.saveError') });
      }
    }
  }
};
</script>
