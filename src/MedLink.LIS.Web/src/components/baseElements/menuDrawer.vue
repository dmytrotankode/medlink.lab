<!--
  MedLink LIS — бокове меню (темний drawer #212121, активний пункт із лівою смугою $primary),
  структура як у evomis/src/App.View/src/components/baseElements/menuDrawer.vue.
  Для перенесення в evomis: групи «Процеси / Довідники / Інтеграції / Адміністрування» додаються як
  секція «Лабораторія (ЛІС)» в існуючий drawer.
-->
<template>
  <q-drawer
    :value="value"
    @input="$emit('input', $event)"
    show-if-above
    :width="236"
    :breakpoint="1024"
    content-class="nav-drawer"
    data-testid="labMenuDrawer"
  >
    <div class="drawer-header row items-center no-wrap">
      <q-icon name="fas fa-flask" color="light-blue-4" size="20px" class="q-mr-sm" />
      <div>
        <div class="text-white text-weight-bold" style="font-size: 13.5px; line-height: 1.1">{{ $t('menu.title') }}</div>
        <div class="drawer-header-title" style="font-size: 10px">{{ $t('menu.subtitle') }}</div>
      </div>
    </div>

    <q-scroll-area style="height: calc(100% - 52px)">
      <q-list dense padding>
        <template v-for="group in groups">
          <q-item-label :key="group.title" header>{{ $tr(group.title) }}</q-item-label>
          <q-item
            v-for="item in group.items"
            :key="item.name"
            clickable
            v-ripple
            :to="item.to"
            :data-testid="'nav-' + item.name"
            active-class="nav-active-item"
            :exact="item.exact"
          >
            <q-item-section avatar style="min-width: 32px">
              <q-icon :name="item.icon" size="17px" />
            </q-item-section>
            <q-item-section>
              <q-item-label>{{ $tr(item.label) }}</q-item-label>
            </q-item-section>
            <q-item-section v-if="badge(item)" side>
              <q-badge :color="badge(item).color" :text-color="badge(item).textColor || 'white'">{{ badge(item).label }}<q-tooltip v-if="badge(item).hint">{{ $tr(badge(item).hint) }}</q-tooltip></q-badge>
            </q-item-section>
          </q-item>
          <q-separator :key="group.title + '-sep'" class="q-my-xs" />
        </template>

        <q-item-label header>{{ $tr('Кабінет пацієнта') }}</q-item-label>
        <q-item clickable v-ripple :to="{ name: 'portal-home' }" active-class="nav-active-item">
          <q-item-section avatar style="min-width: 32px"><q-icon name="fas fa-user-circle" size="17px" /></q-item-section>
          <q-item-section><q-item-label>{{ $tr('Кабінет пацієнта') }}</q-item-label></q-item-section>
          <q-item-section side><q-icon name="open_in_new" size="14px" /></q-item-section>
        </q-item>

        <div class="q-pa-md text-caption" style="color: #6b7280; font-size: 11px">
          {{ $t('common.footer') }}<br>
          <span v-if="lastRefreshAt">{{ $t('common.updated') }} {{ lastRefreshAt | datetime }}</span>
        </div>
      </q-list>
    </q-scroll-area>
  </q-drawer>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { mapGetters, mapState } from 'vuex';
import { routeAllowed } from '../../utils/menuAccess';

export default {
  name: 'MenuDrawer',
  props: {
    value: { type: Boolean, default: true }
  },
  data () {
    return { standConsoleEnabled: false };
  },
  watch: {
    rights: { immediate: true, handler () { this.probeStandConsole(); } }
  },
  computed: {
    ...mapGetters('laboratory', ['panicCount', 'citoCount', 'needsReviewCount', 'lockoutCount']),
    ...mapState('laboratory', ['lastRefreshAt', 'summary']),
    ...mapState('context', ['rights', 'user']),
    groups () {
      const groups = [
        {
          title: _tr('Процеси'),
          items: [
            { name: 'dashboard', label: _tr('Дашборд'), icon: 'fas fa-tachometer-alt', to: { name: 'lab-dashboard' } },
            { name: 'orders', label: _tr('Реєстрація направлень'), icon: 'fas fa-file-medical', to: { name: 'lab-orders' }, badgeKey: 'cito' },
            { name: 'patients', label: _tr('Пацієнти'), icon: 'fas fa-address-card', to: { name: 'lab-patients' } },
            { name: 'referrals', label: _tr('Журнал направлень'), icon: 'fas fa-clipboard-list', to: { name: 'lab-referrals' } },
            { name: 'refs', label: _tr('Вхідні направлення'), icon: 'fas fa-inbox', to: { name: 'lab-incoming-referrals' }, badgeKey: 'distribution' },
            { name: 'work', label: _tr('Робота за направленнями'), icon: 'fas fa-tasks', to: { name: 'lab-work' } },
            { name: 'dispatch', label: _tr('Диспетчерський пост'), icon: 'fas fa-broadcast-tower', to: { name: 'lab-dispatch' } },
            { name: 'cito-live', label: _tr('CITO наживо'), icon: 'fas fa-bolt', to: { name: 'lab-cito-live' } },
            { name: 'mass-casualty', label: _tr('Масове надходження'), icon: 'fas fa-ambulance', to: { name: 'lab-mass-casualty' } },
            { name: 'matrix', label: _tr('Матриця призначень'), icon: 'fas fa-th', to: { name: 'lab-order-matrix' } },
            { name: 'phlebotomy', label: _tr('Пункт забору'), icon: 'fas fa-syringe', to: { name: 'lab-phlebotomy' } },
            { name: 'reception', label: _tr('Прийом проб'), icon: 'fas fa-inbox', to: { name: 'lab-reception' } },
            { name: 'queue', label: _tr('Електронна черга'), icon: 'fas fa-people-arrows', to: { name: 'lab-queue' } },
            { name: 'journal', label: _tr('Журнал відділення'), icon: 'fas fa-book', to: { name: 'lab-section-journal' } },
            { name: 'registration-journals', label: _tr('Реєстраційні журнали'), icon: 'fas fa-book-open', to: { name: 'lab-registration-journals' } },
            { name: 'logistics', label: _tr('Логістика'), icon: 'fas fa-truck', to: { name: 'lab-logistics' } },
            { name: 'courier-routes', label: _tr('Маршрути кур\'єра'), icon: 'fas fa-route', to: { name: 'lab-courier-routes' } },
            { name: 'courier-scan', label: _tr('Кур\'єр: сканування'), icon: 'fas fa-qrcode', to: { name: 'lab-courier-scan' } },
            { name: 'downtime', label: _tr('Простій ЛІС і офлайн-пункти'), icon: 'fas fa-plug', to: { name: 'lab-downtime' } },
            { name: 'work-racks', label: _tr('Робочі штативи'), icon: 'fas fa-vials', to: { name: 'lab-work-racks' } },
            { name: 'preanalytics-setup', label: _tr('Пункти забору'), icon: 'fas fa-map-marker-alt', to: { name: 'lab-preanalytics-setup' } },
            { name: 'clients', label: _tr('Клієнти (клініки)'), icon: 'fas fa-handshake', to: { name: 'lab-clients' } },
            { name: 'districts', label: _tr('Клініки-замовники'), icon: 'fas fa-clinic-medical', to: { name: 'lab-districts' } },
            { name: 'partner-access', label: _tr('Доступ до порталів'), icon: 'fas fa-key', to: { name: 'lab-partner-access' } },
            { name: 'send-out', label: _tr('Зовнішні лабораторії'), icon: 'fas fa-share-square', to: { name: 'lab-send-out' } },
            { name: 'workstation', label: _tr('Робочий стіл лаборанта'), icon: 'fas fa-microscope', to: { name: 'lab-workstation' }, badgeKey: 'pending' },
            { name: 'verification', label: _tr('Верифікація'), icon: 'fas fa-check-double', to: { name: 'lab-verification' } },
            { name: 'validation', label: _tr('Валідація та критичні значення'), icon: 'fas fa-user-check', to: { name: 'lab-validation' }, badgeKey: 'panic' },
            { name: 'qc', label: _tr('Контроль якості'), icon: 'fas fa-chart-line', to: { name: 'lab-qc' }, badgeKey: 'lockout' },
            { name: 'qc-iso', label: _tr('ВКЯ: Sigma та ризики'), icon: 'fas fa-ruler-combined', to: { name: 'lab-qc-iso' } },
            { name: 'eqa', label: _tr('Зовнішня оцінка якості'), icon: 'fas fa-globe-europe', to: { name: 'lab-eqa' } },
            { name: 'calibration', label: _tr('Калібрування приладів'), icon: 'fas fa-sliders-h', to: { name: 'lab-calibration' } },
            { name: 'quality', label: _tr('Якість і персонал'), icon: 'fas fa-user-shield', to: { name: 'lab-quality' } },
            { name: 'nonconformities', label: _tr('Журнал невідповідностей'), icon: 'fas fa-exclamation-triangle', to: { name: 'lab-nonconformities' } },
            { name: 'critical-journal', label: _tr('Журнал критичних значень'), icon: 'fas fa-exclamation-circle', to: { name: 'lab-critical-journal' } },
            { name: 'result-access', label: _tr('Журнал доступу до результатів'), icon: 'fas fa-user-secret', to: { name: 'lab-result-access' } },
            { name: 'finance', label: _tr('Фінанси'), icon: 'fas fa-coins', to: { name: 'lab-finance' } },
            { name: 'biobank', label: _tr('Біобанк'), icon: 'fas fa-snowflake', to: { name: 'lab-biobank' } },
            { name: 'biobank-retention', label: _tr('Строки зберігання й утилізація'), icon: 'fas fa-dumpster', to: { name: 'lab-biobank-retention' } },
            { name: 'reagents', label: _tr('Реагенти'), icon: 'fas fa-boxes', to: { name: 'lab-reagents' } },
            { name: 'stock', label: _tr('Склад і собівартість'), icon: 'fas fa-warehouse', to: { name: 'lab-stock' } },
            { name: 'equipment', label: _tr('Обладнання'), icon: 'fas fa-tools', to: { name: 'lab-equipment' } },
            { name: 'plate-assays', label: _tr('ПЛР та ІФА'), icon: 'fas fa-dna', to: { name: 'lab-plate-assays' } },
            { name: 'microbiology', label: _tr('Мікробіологія'), icon: 'fas fa-bacterium', to: { name: 'lab-microbiology' } },
            { name: 'micro-tools', label: _tr('Мікробіологія: правила й статистика'), icon: 'fas fa-chart-bar', to: { name: 'lab-micro-tools' } },
            { name: 'antibiogram', label: _tr('Антибіотикограма закладу'), icon: 'fas fa-th', to: { name: 'lab-antibiogram' } },
            { name: 'epi-signals', label: _tr('Епідмоніторинг'), icon: 'fas fa-virus', to: { name: 'lab-epi-signals' } },
            { name: 'service-resources', label: _tr('Ресурси послуги'), icon: 'fas fa-people-carry', to: { name: 'lab-service-resources' } },
            { name: 'route-maps', label: _tr('Технологічні карти'), icon: 'fas fa-route', to: { name: 'lab-route-maps' } },
            { name: 'utilization', label: _tr('Зайнятість ресурсів'), icon: 'fas fa-th', to: { name: 'lab-utilization' } },
            { name: 'kpi', label: _tr('Показники лабораторії'), icon: 'fas fa-tachometer-alt', to: { name: 'lab-kpi' } },
            { name: 'tat', label: _tr('Аналітика TAT'), icon: 'fas fa-chart-pie', to: { name: 'lab-analytics-tat' } },
            { name: 'reports', label: _tr('Звіти лабораторії'), icon: 'fas fa-file-alt', to: { name: 'lab-reports' } },
            { name: 'report-tools', label: _tr('Видача й автоматизація звітів'), icon: 'fas fa-paper-plane', to: { name: 'lab-report-tools' } },
            { name: 'documents', label: _tr('Документи лабораторії'), icon: 'fas fa-file-word', to: { name: 'lab-documents' } },
            { name: 'blood-group-journal', label: _tr('Журнал групи крові і резус'), icon: 'fas fa-tint', to: { name: 'lab-blood-group-journal' } },
            { name: 'ehealth', label: _tr('Відправка в ЄСОЗ'), icon: 'fas fa-cloud-upload-alt', to: { name: 'lab-ehealth' } },
            { name: 'notifications', label: _tr('Сповіщення'), icon: 'fas fa-bell', to: { name: 'lab-notifications' } }
          ]
        },
        {
          title: _tr('Патоморфологія'),
          items: [
            { name: 'path-cases', label: _tr('Журнал справ'), icon: 'fas fa-folder-open', to: { name: 'lab-path-cases' }, exact: true, badgeKey: 'pathOverdue' },
            { name: 'path-intake', label: _tr('Прийом матеріалу'), icon: 'fas fa-box-open', to: { name: 'lab-path-intake' }, badgeKey: 'pathIncoming' },
            { name: 'path-cito', label: _tr('Термінові інтраопераційні'), icon: 'fas fa-stopwatch', to: { name: 'lab-path-cito' }, badgeKey: 'pathCito' },
            { name: 'path-archive', label: _tr('Архів блоків і скелець'), icon: 'fas fa-archive', to: { name: 'lab-path-archive' } },
            { name: 'path-analytics', label: _tr('Аналітика якості'), icon: 'fas fa-chart-line', to: { name: 'lab-path-analytics' } }
          ]
        },
        {
          title: _tr('Цитологія'),
          items: [
            { name: 'cyto-cases', label: _tr('Журнал цитології'), icon: 'fas fa-microscope', to: { name: 'lab-cyto-cases' }, exact: true },
            { name: 'cyto-intake', label: _tr('Прийом цитології'), icon: 'fas fa-box-open', to: { name: 'lab-path-intake', query: { kind: 'cyto' } } }
          ]
        },
        {
          title: _tr('Довідники'),
          items: [
            { name: 'pricing', label: _tr('Прайси та платники'), icon: 'fas fa-file-invoice-dollar', to: { name: 'lab-pricing' } },
            { name: 'report-templates', label: _tr('Шаблони бланків'), icon: 'fas fa-file-alt', to: { name: 'lab-report-templates' } },
            { name: 'critical-values', label: _tr('Критичні значення'), icon: 'fas fa-exclamation-triangle', to: { name: 'lab-critical-values' } },
            { name: 'conclusion-templates', label: _tr('Шаблони висновку'), icon: 'fas fa-file-medical', to: { name: 'lab-conclusion-templates' } },
            { name: 'norms', label: _tr('Послуги та норми'), icon: 'fas fa-sliders-h', to: { name: 'lab-norms' } },
            { name: 'sections', label: _tr('Підрозділи лабораторії'), icon: 'fas fa-sitemap', to: { name: 'lab-sections' }, exact: true },
            { name: 'd-tests', label: _tr('Показники'), icon: 'fas fa-list-ol', to: { name: 'lab-dictionary', params: { name: 'tests' } } },
            { name: 'd-bio', label: _tr('Біоматеріали'), icon: 'fas fa-tint', to: { name: 'lab-dictionary', params: { name: 'biomaterials' } } },
            { name: 'd-tubes', label: _tr('Пробірки'), icon: 'fas fa-vial', to: { name: 'lab-dictionary', params: { name: 'tube-types' } } },
            { name: 'd-methods', label: _tr('Методики'), icon: 'fas fa-flask', to: { name: 'lab-dictionary', params: { name: 'method-types' } } },
            { name: 'd-atypes', label: _tr('Моделі аналізаторів'), icon: 'fas fa-server', to: { name: 'lab-dictionary', params: { name: 'analyzer-types' } } },
            { name: 'd-reflex', label: _tr('Reflex-правила'), icon: 'fas fa-random', to: { name: 'lab-dictionary', params: { name: 'reflex-rules' } } },
            { name: 'path-dict', label: _tr('Довідники патоморфології'), icon: 'fas fa-book-medical', to: { name: 'lab-path-dictionaries' } },
            { name: 'd-micro', label: _tr('Мікроорганізми / антибіотики'), icon: 'fas fa-disease', to: { name: 'lab-dictionary', params: { name: 'organisms' } } }
          ]
        },
        {
          title: _tr('Інтеграції'),
          items: [
            { name: 'analyzers', label: _tr('Аналізатори та коннектори'), icon: 'fas fa-network-wired', to: { name: 'lab-analyzers' }, exact: true },
            { name: 'analyzer-services', label: _tr('Послуги ЄСОЗ та аналізатори'), icon: 'fas fa-project-diagram', to: { name: 'lab-analyzer-services' } },
            { name: 'mis-operations', label: _tr('Операції МІС'), icon: 'fas fa-hospital-user', to: { name: 'lab-mis-operations' } },
            { name: 'mail-cards', label: _tr('Пошта направлень (РМК)'), icon: 'fas fa-envelope-open-text', to: { name: 'lab-mail-cards' } },
            { name: 'messages', label: _tr('Журнал обміну'), icon: 'fas fa-exchange-alt', to: { name: 'lab-analyzer-messages' } },
            { name: 'import', label: _tr('Імпорт результатів'), icon: 'fas fa-file-import', to: { name: 'lab-import' } },
            { name: 'integrations', label: _tr('API, FHIR і вебхуки'), icon: 'fas fa-plug', to: { name: 'lab-integrations' } }
          ]
        },
        {
          title: _tr('Адміністрування'),
          items: [
            { name: 'settings', label: _tr('Налаштування лабораторії'), icon: 'fas fa-cog', to: { name: 'lab-admin-settings' } },
            { name: 'organizations', label: _tr('Організації'), icon: 'fas fa-hospital', to: { name: 'lab-global-admin' }, globalAdmin: true },
            { name: 'users', label: _tr('Співробітники'), icon: 'fas fa-users', to: { name: 'lab-admin-users' } },
            { name: 'access', label: _tr('Права доступу'), icon: 'fas fa-user-lock', to: { name: 'lab-admin-access' } },
            { name: 'audit', label: _tr('Аудит'), icon: 'fas fa-history', to: { name: 'lab-audit' } },
            { name: 'admin-tools', label: _tr('Службові інструменти'), icon: 'fas fa-tools', to: { name: 'lab-admin-tools' } },
            { name: 'monitoring', label: _tr('Моніторинг'), icon: 'fas fa-heartbeat', to: { name: 'lab-monitoring' } },
            { name: 'db-maintenance', label: _tr('Обслуговування БД'), icon: 'fas fa-database', to: { name: 'lab-admin-db' } },
            { name: 'updates', label: _tr('Версія й оновлення'), icon: 'fas fa-sync-alt', to: { name: 'lab-admin-updates' } },
            { name: 'licensing', label: _tr('Ліцензування й облік'), icon: 'fas fa-id-card', to: { name: 'lab-admin-licensing' } },
            { name: 'terralab', label: _tr('Міграція з TerraLab'), icon: 'fas fa-file-import', to: { name: 'lab-admin-terralab' } },
            { name: 'fleet', label: _tr('Парк приладів'), icon: 'fas fa-microscope', to: { name: 'lab-admin-fleet' } },
            { name: 'stand-console', label: _tr('Пульт показу'), icon: 'fas fa-gamepad', to: { name: 'lab-stand-console' }, standConsole: true }
          ]
        },
        {
          title: _tr('Допомога'),
          items: [
            { name: 'support', label: _tr('Звернення до підтримки'), icon: 'fas fa-life-ring', to: { name: 'lab-support' } }
          ]
        }
      ];
      const modules = this.$store.getters['context/modules'];
      return groups.map(g => ({ ...g, items: g.items.filter(i => (i.globalAdmin !== true || (this.user && this.user.isGlobalAdmin)) && (i.standConsole !== true || this.standConsoleEnabled) && routeAllowed(i.to && i.to.name, this.rights, modules, this.user)) })).filter(g => g.items.length);
    }
  },
  methods: {
    probeStandConsole () {
      const modules = this.$store.getters['context/modules'];
      if (this.standConsoleEnabled || !this.$api || !routeAllowed('lab-stand-console', this.rights, modules, this.user)) return;
      this.$api.standConsoleStatus().then(s => { this.standConsoleEnabled = !!(s && s.enabled); }).catch(() => { this.standConsoleEnabled = false; });
    },
    badge (item) {
      switch (item.badgeKey) {
        case 'panic':
          return this.panicCount > 0 ? { label: String(this.panicCount), color: 'negative', hint: _tr('Критичні результати без дзвінка за останні 72 години') } : null;
        case 'cito':
          return this.citoCount > 0 ? { label: String(this.citoCount), color: 'deep-orange-6', hint: _tr('Термінові направлення') } : null;
        case 'pending': {
          const n = Number(this.summary && this.summary.pending) || 0;
          return n > 0 ? { label: String(n), color: 'teal-6' } : null;
        }
        case 'distribution': {
          const n = Number(this.summary && this.summary.distributionPending) || 0;
          return n > 0 ? { label: String(n), color: 'orange-7' } : null;
        }
        case 'pathIncoming':
        case 'pathCito':
        case 'pathOverdue': {
          const key = { pathIncoming: 'pathologyIncoming', pathCito: 'pathologyCito', pathOverdue: 'pathologyOverdue' }[item.badgeKey];
          const n = Number(this.summary && this.summary[key]) || 0;
          const color = { pathIncoming: 'orange-7', pathCito: 'negative', pathOverdue: 'red-5' }[item.badgeKey];
          const hint = { pathIncoming: _tr('Направлень у черзі прийому'), pathCito: _tr('Термінових справ у роботі'), pathOverdue: _tr('Прострочених справ') }[item.badgeKey];
          return n > 0 ? { label: String(n), color, hint } : null;
        }
        case 'lockout':
          return this.lockoutCount > 0 ? { label: 'Lock', color: 'purple-6', hint: _tr('Активні блокування за ВКЯ') } : null;
        default:
          return null;
      }
    }
  }
};
</script>
