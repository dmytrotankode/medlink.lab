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
      <medlink-hint class="q-ml-auto" text="Навігація модуля — секція «Лабораторія» в меню МІС" detail="У реальній системі пункти цього меню додаються до бічного меню МедЛінк як секція «Лабораторія»; маршрути /laboratory/* лишаються нашими." />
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
import { mapGetters, mapState } from 'vuex';
import { routeAllowed } from '../../utils/menuAccess';
import MedlinkHint from '../medlink-shell/MedlinkHint.vue';

export default {
  name: 'MenuDrawer',
  components: { MedlinkHint },
  props: {
    value: { type: Boolean, default: true }
  },
  computed: {
    ...mapGetters('laboratory', ['panicCount', 'citoCount', 'needsReviewCount', 'lockoutCount']),
    ...mapState('laboratory', ['lastRefreshAt', 'summary']),
    ...mapState('context', ['rights']),
    groups () {
      const groups = [
        {
          title: 'Процеси',
          items: [
            { name: 'dashboard', label: 'Дашборд', icon: 'fas fa-tachometer-alt', to: { name: 'lab-dashboard' } },
            { name: 'orders', label: 'Реєстрація направлень', icon: 'fas fa-file-medical', to: { name: 'lab-orders' }, badgeKey: 'cito' },
            { name: 'referrals', label: 'Журнал направлень', icon: 'fas fa-clipboard-list', to: { name: 'lab-referrals' } },
            { name: 'refs', label: 'Вхідні направлення', icon: 'fas fa-inbox', to: { name: 'lab-incoming-referrals' }, badgeKey: 'distribution' },
            { name: 'work', label: 'Робота за направленнями', icon: 'fas fa-tasks', to: { name: 'lab-work' } },
            { name: 'dispatch', label: 'Диспетчерський пост', icon: 'fas fa-broadcast-tower', to: { name: 'lab-dispatch' } },
            { name: 'cito-live', label: 'CITO наживо', icon: 'fas fa-bolt', to: { name: 'lab-cito-live' } },
            { name: 'matrix', label: 'Матриця призначень', icon: 'fas fa-th', to: { name: 'lab-order-matrix' } },
            { name: 'phlebotomy', label: 'Пункт забору', icon: 'fas fa-syringe', to: { name: 'lab-phlebotomy' } },
            { name: 'queue', label: 'Електронна черга', icon: 'fas fa-people-arrows', to: { name: 'lab-queue' } },
            { name: 'journal', label: 'Журнал відділення', icon: 'fas fa-book', to: { name: 'lab-section-journal' } },
            { name: 'logistics', label: 'Логістика', icon: 'fas fa-truck', to: { name: 'lab-logistics' } },
            { name: 'courier-routes', label: "Маршрути кур'єра", icon: 'fas fa-route', to: { name: 'lab-courier-routes' } },
            { name: 'courier-scan', label: "Кур'єр: сканування", icon: 'fas fa-qrcode', to: { name: 'lab-courier-scan' } },
            { name: 'downtime', label: 'Простій ЛІС і офлайн-пункти', icon: 'fas fa-plug', to: { name: 'lab-downtime' } },
            { name: 'work-racks', label: 'Робочі штативи', icon: 'fas fa-vials', to: { name: 'lab-work-racks' } },
            { name: 'preanalytics-setup', label: 'Пункти забору', icon: 'fas fa-map-marker-alt', to: { name: 'lab-preanalytics-setup' } },
            { name: 'clients', label: 'Клієнти (клініки)', icon: 'fas fa-handshake', to: { name: 'lab-clients' } },
            { name: 'partner-access', label: 'Доступ до порталів', icon: 'fas fa-key', to: { name: 'lab-partner-access' } },
            { name: 'send-out', label: 'Зовнішні лабораторії', icon: 'fas fa-share-square', to: { name: 'lab-send-out' } },
            { name: 'workstation', label: 'Робочий стіл лаборанта', icon: 'fas fa-microscope', to: { name: 'lab-workstation' }, badgeKey: 'pending' },
            { name: 'validation', label: 'Валідація та паніка', icon: 'fas fa-user-check', to: { name: 'lab-validation' }, badgeKey: 'panic' },
            { name: 'qc', label: 'Контроль якості', icon: 'fas fa-chart-line', to: { name: 'lab-qc' }, badgeKey: 'lockout' },
            { name: 'qc-iso', label: 'ВКЯ: Sigma та ризики', icon: 'fas fa-ruler-combined', to: { name: 'lab-qc-iso' } },
            { name: 'eqa', label: 'Зовнішня оцінка якості', icon: 'fas fa-globe-europe', to: { name: 'lab-eqa' } },
            { name: 'calibration', label: 'Калібрування приладів', icon: 'fas fa-sliders-h', to: { name: 'lab-calibration' } },
            { name: 'quality', label: 'Якість і персонал', icon: 'fas fa-user-shield', to: { name: 'lab-quality' } },
            { name: 'nonconformities', label: 'Журнал невідповідностей', icon: 'fas fa-exclamation-triangle', to: { name: 'lab-nonconformities' } },
            { name: 'result-access', label: 'Журнал доступу до результатів', icon: 'fas fa-user-secret', to: { name: 'lab-result-access' } },
            { name: 'finance', label: 'Фінанси', icon: 'fas fa-coins', to: { name: 'lab-finance' } },
            { name: 'biobank', label: 'Біобанк', icon: 'fas fa-snowflake', to: { name: 'lab-biobank' } },
            { name: 'biobank-retention', label: 'Строки зберігання й утилізація', icon: 'fas fa-dumpster', to: { name: 'lab-biobank-retention' } },
            { name: 'reagents', label: 'Реагенти', icon: 'fas fa-boxes', to: { name: 'lab-reagents' } },
            { name: 'stock', label: 'Склад і собівартість', icon: 'fas fa-warehouse', to: { name: 'lab-stock' } },
            { name: 'equipment', label: 'Обладнання', icon: 'fas fa-tools', to: { name: 'lab-equipment' } },
            { name: 'plate-assays', label: 'ПЛР та ІФА', icon: 'fas fa-dna', to: { name: 'lab-plate-assays' } },
            { name: 'microbiology', label: 'Мікробіологія', icon: 'fas fa-bacterium', to: { name: 'lab-microbiology' } },
            { name: 'micro-tools', label: 'Мікробіологія: правила й статистика', icon: 'fas fa-chart-bar', to: { name: 'lab-micro-tools' } },
            { name: 'service-resources', label: 'Ресурси послуги', icon: 'fas fa-people-carry', to: { name: 'lab-service-resources' } },
            { name: 'route-maps', label: 'Технологічні карти', icon: 'fas fa-route', to: { name: 'lab-route-maps' } },
            { name: 'utilization', label: 'Зайнятість ресурсів', icon: 'fas fa-th', to: { name: 'lab-utilization' } },
            { name: 'tat', label: 'Аналітика TAT', icon: 'fas fa-chart-pie', to: { name: 'lab-analytics-tat' } },
            { name: 'reports', label: 'Звіти лабораторії', icon: 'fas fa-file-alt', to: { name: 'lab-reports' } },
            { name: 'report-tools', label: 'Видача й автоматизація звітів', icon: 'fas fa-paper-plane', to: { name: 'lab-report-tools' } },
            { name: 'documents', label: 'Документи лабораторії', icon: 'fas fa-file-word', to: { name: 'lab-documents' } },
            { name: 'blood-group-journal', label: 'Журнал групи крові і резус', icon: 'fas fa-tint', to: { name: 'lab-blood-group-journal' } },
            { name: 'ehealth', label: 'Відправка в ЄСОЗ', icon: 'fas fa-cloud-upload-alt', to: { name: 'lab-ehealth' } },
            { name: 'notifications', label: 'Сповіщення', icon: 'fas fa-bell', to: { name: 'lab-notifications' } }
          ]
        },
        {
          title: 'Патоморфологія',
          items: [
            { name: 'path-cases', label: 'Журнал справ', icon: 'fas fa-folder-open', to: { name: 'lab-path-cases' }, exact: true, badgeKey: 'pathOverdue' },
            { name: 'path-intake', label: 'Прийом матеріалу', icon: 'fas fa-box-open', to: { name: 'lab-path-intake' }, badgeKey: 'pathIncoming' },
            { name: 'path-cito', label: 'Термінові інтраопераційні', icon: 'fas fa-stopwatch', to: { name: 'lab-path-cito' }, badgeKey: 'pathCito' },
            { name: 'path-archive', label: 'Архів блоків і скелець', icon: 'fas fa-archive', to: { name: 'lab-path-archive' } },
            { name: 'path-analytics', label: 'Аналітика якості', icon: 'fas fa-chart-line', to: { name: 'lab-path-analytics' } }
          ]
        },
        {
          title: 'Цитологія',
          items: [
            { name: 'cyto-cases', label: 'Журнал цитології', icon: 'fas fa-microscope', to: { name: 'lab-cyto-cases' }, exact: true },
            { name: 'cyto-intake', label: 'Прийом цитології', icon: 'fas fa-box-open', to: { name: 'lab-path-intake', query: { kind: 'cyto' } } }
          ]
        },
        {
          title: 'Довідники',
          items: [
            { name: 'pricing', label: 'Прайси та платники', icon: 'fas fa-file-invoice-dollar', to: { name: 'lab-pricing' } },
            { name: 'report-templates', label: 'Шаблони бланків', icon: 'fas fa-file-alt', to: { name: 'lab-report-templates' } },
            { name: 'critical-values', label: 'Критичні значення', icon: 'fas fa-exclamation-triangle', to: { name: 'lab-critical-values' } },
            { name: 'conclusion-templates', label: 'Шаблони висновку', icon: 'fas fa-file-medical', to: { name: 'lab-conclusion-templates' } },
            { name: 'norms', label: 'Послуги та норми', icon: 'fas fa-sliders-h', to: { name: 'lab-norms' } },
            { name: 'sections', label: 'Підрозділи лабораторії', icon: 'fas fa-sitemap', to: { name: 'lab-sections' }, exact: true },
            { name: 'd-tests', label: 'Показники', icon: 'fas fa-list-ol', to: { name: 'lab-dictionary', params: { name: 'tests' } } },
            { name: 'd-bio', label: 'Біоматеріали', icon: 'fas fa-tint', to: { name: 'lab-dictionary', params: { name: 'biomaterials' } } },
            { name: 'd-tubes', label: 'Пробірки', icon: 'fas fa-vial', to: { name: 'lab-dictionary', params: { name: 'tube-types' } } },
            { name: 'd-methods', label: 'Методики', icon: 'fas fa-flask', to: { name: 'lab-dictionary', params: { name: 'method-types' } } },
            { name: 'd-atypes', label: 'Моделі аналізаторів', icon: 'fas fa-server', to: { name: 'lab-dictionary', params: { name: 'analyzer-types' } } },
            { name: 'd-reflex', label: 'Reflex-правила', icon: 'fas fa-random', to: { name: 'lab-dictionary', params: { name: 'reflex-rules' } } },
            { name: 'path-dict', label: 'Довідники патоморфології', icon: 'fas fa-book-medical', to: { name: 'lab-path-dictionaries' } },
            { name: 'd-micro', label: 'Мікроорганізми / антибіотики', icon: 'fas fa-disease', to: { name: 'lab-dictionary', params: { name: 'organisms' } } }
          ]
        },
        {
          title: 'Інтеграції',
          items: [
            { name: 'analyzers', label: 'Аналізатори та коннектори', icon: 'fas fa-network-wired', to: { name: 'lab-analyzers' }, exact: true },
            { name: 'analyzer-services', label: 'Послуги ЄСОЗ та аналізатори', icon: 'fas fa-project-diagram', to: { name: 'lab-analyzer-services' } },
            { name: 'mis-operations', label: 'Операції МІС', icon: 'fas fa-hospital-user', to: { name: 'lab-mis-operations' } },
            { name: 'mail-cards', label: 'Пошта направлень (РМК)', icon: 'fas fa-envelope-open-text', to: { name: 'lab-mail-cards' } },
            { name: 'messages', label: 'Журнал обміну', icon: 'fas fa-exchange-alt', to: { name: 'lab-analyzer-messages' } },
            { name: 'import', label: 'Імпорт результатів', icon: 'fas fa-file-import', to: { name: 'lab-import' } }
          ]
        },
        {
          title: 'Адміністрування',
          items: [
            { name: 'settings', label: 'Налаштування лабораторії', icon: 'fas fa-cog', to: { name: 'lab-admin-settings' } },
            { name: 'users', label: 'Співробітники', icon: 'fas fa-users', to: { name: 'lab-admin-users' } },
            { name: 'access', label: 'Права доступу', icon: 'fas fa-user-lock', to: { name: 'lab-admin-access' } },
            { name: 'audit', label: 'Аудит', icon: 'fas fa-history', to: { name: 'lab-audit' } },
            { name: 'admin-tools', label: 'Службові інструменти', icon: 'fas fa-tools', to: { name: 'lab-admin-tools' } },
            { name: 'monitoring', label: 'Моніторинг', icon: 'fas fa-heartbeat', to: { name: 'lab-monitoring' } },
            { name: 'db-maintenance', label: 'Обслуговування БД', icon: 'fas fa-database', to: { name: 'lab-admin-db' } },
            { name: 'updates', label: 'Версія й оновлення', icon: 'fas fa-sync-alt', to: { name: 'lab-admin-updates' } },
            { name: 'licensing', label: 'Ліцензування й облік', icon: 'fas fa-id-card', to: { name: 'lab-admin-licensing' } },
            { name: 'terralab', label: 'Міграція з TerraLab', icon: 'fas fa-file-import', to: { name: 'lab-admin-terralab' } },
            { name: 'fleet', label: 'Парк приладів', icon: 'fas fa-microscope', to: { name: 'lab-admin-fleet' } }
          ]
        },
        {
          title: 'Допомога',
          items: [
            { name: 'support', label: 'Звернення до підтримки', icon: 'fas fa-life-ring', to: { name: 'lab-support' } }
          ]
        }
      ];
      const modules = this.$store.getters['context/modules'];
      return groups.map(g => ({ ...g, items: g.items.filter(i => routeAllowed(i.to && i.to.name, this.rights, modules)) })).filter(g => g.items.length);
    }
  },
  methods: {
    badge (item) {
      switch (item.badgeKey) {
        case 'panic':
          return this.panicCount > 0 ? { label: `${this.panicCount} CITO`, color: 'negative', hint: 'Усі невирішені критичні результати без дзвінка — за весь час' } : null;
        case 'cito':
          return this.citoCount > 0 ? { label: String(this.citoCount), color: 'deep-orange-6', hint: 'Термінові направлення' } : null;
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
          const hint = { pathIncoming: 'Направлень у черзі прийому', pathCito: 'Термінових справ у роботі', pathOverdue: 'Прострочених справ' }[item.badgeKey];
          return n > 0 ? { label: String(n), color, hint } : null;
        }
        case 'lockout':
          return this.lockoutCount > 0 ? { label: 'Lock', color: 'purple-6', hint: 'Активні блокування за ВКЯ' } : null;
        default:
          return null;
      }
    }
  }
};
</script>
