<template>
  <q-layout view="hHh LpR fFf" class="base-layout">
    <q-header id="main-header" :reveal-offset="80">
      <medlink-shell @logout="logOut" />
      <div class="brand-gradient-line" />
      <q-toolbar class="q-px-sm" style="min-height: 52px">
        <q-btn flat dense round icon="menu" color="grey-8" :aria-label="$t('header.menu')" data-testid="menuToggle" @click="toggleDrawer" />

        <router-link :to="{ name: 'lab-dashboard' }" class="row items-center no-wrap q-ml-sm text-dark" style="text-decoration: none">
          <div data-guide-id="dashboard-brand" class="brand-logo-box q-mr-sm">
            <q-icon name="fas fa-flask" size="18px" />
          </div>
          <div class="column">
            <div class="text-weight-bold" style="font-size: 16px; line-height: 1.1">MedLink LIS <span class="text-primary">4.0</span></div>
            <div class="text-caption text-grey-7 ellipsis" style="font-size: 11.5px; line-height: 1.1; max-width: 260px">{{ labName }}</div>
          </div>
        </router-link>
        <medlink-hint text="Шапка, головне меню та плитка «Лабораторія» — з МІС" :detail="$tr('У реальній системі верхню смугу, перемикач профілю/організації та плитку модуля надає фронт МедЛінк; лабораторія вбудовується під нею.')" />

        <q-space />

        <!-- Глобальний пошук за штрихкодом -->
        <q-input
          data-guide-id="dashboard-barcode-input"
          v-model="barcodeQuery"
          data-testid="headerBarcode"
          dense
          outlined
          class="header-barcode gt-xs q-mr-sm"
          :placeholder="$t('header.barcode')"
          bg-color="white"
          :loading="barcodeSearching"
          @keyup.enter="searchBarcode"
        >
          <template v-slot:prepend><q-icon name="qr_code_scanner" size="18px" /></template>
          <template v-slot:append>
            <q-btn data-guide-id="dashboard-barcode-btn" flat dense round icon="search" size="sm" @click="searchBarcode" />
          </template>
        </q-input>

        <!-- Індикатор шлюзу аналізаторів -->
        <router-link :to="{ name: 'lab-analyzers' }" class="header-chip gt-sm q-mr-sm" :class="gatewayClass" style="text-decoration: none" data-testid="headerGateway">
          <q-icon :name="gatewayOnline > 0 ? 'wifi' : 'wifi_off'" size="15px" />
          <span data-guide-id="header-gateway-badge">{{ $t('header.gateway') }} {{ gatewayLabel }}</span>
          <q-tooltip>{{ $tr("Шлюз аналізаторів: приладів на зв'язку {0} з {1} активних; коннекторів онлайн {2} з {3}", [gatewayOnline, gatewayTotal, gatewayConnectorsOnline, gatewayConnectorsTotal]) }}</q-tooltip>
        </router-link>

        <!-- Паніка -->
        <router-link v-if="canReadResults" data-testid="headerPanic" :to="{ name: 'lab-validation', query: { tab: 'panic' } }" class="header-chip gt-xs q-mr-sm" :class="panicCount > 0 ? 'header-chip--bad' : 'header-chip--muted'" style="text-decoration: none">
          <q-icon name="priority_high" size="15px" />
          <span>{{ $t('header.critical') }} {{ panicCount }}</span>
          <q-tooltip>{{ $tr('Критичні результати без зареєстрованого дзвінка') }}</q-tooltip>
        </router-link>

        <!-- Lockout ВКЯ -->
        <router-link v-if="lockoutCount > 0" data-testid="headerLockout" :to="{ name: 'lab-qc', query: { tab: 'lockouts' } }" class="header-chip header-chip--warn gt-sm q-mr-sm" style="text-decoration: none">
          <q-icon name="lock" size="15px" />
          <span>{{ $t('header.lockout') }} {{ lockoutCount }}</span>
        </router-link>

        <ehealth-session-chip v-if="canSeeEhealthSession" class="q-mr-sm" />

        <!-- Перемикач мови інтерфейсу (FR-TND-011): вибір зберігається в особистих налаштуваннях -->
        <q-btn-toggle
          :value="$locale"
          dense
          no-caps
          unelevated
          toggle-color="primary"
          color="grey-3"
          text-color="grey-8"
          class="q-mr-sm gt-xs"
          data-testid="languageToggle"
          :options="[{ label: 'UA', value: 'uk', attrs: { 'data-testid': 'lang-uk' } }, { label: 'EN', value: 'en', attrs: { 'data-testid': 'lang-en' } }]"
          @input="switchLocale"
        >
          <q-tooltip>{{ $t('settings.language') }}</q-tooltip>
        </q-btn-toggle>

        <span data-guide-id="dashboard-help" id="guide-help-slot" class="q-mr-sm row items-center" />

        <div v-if="hasActiveUser && organizationName" class="header-chip header-chip--muted gt-xs q-mr-sm" data-testid="headerOrganization">
          <q-icon name="business" size="15px" />
          <span class="ellipsis" style="max-width: 220px">{{ organizationName }}</span>
          <q-tooltip>{{ $t('header.organizationTip') }}</q-tooltip>
        </div>

        <q-badge v-if="standTestMode" color="amber-8" text-color="white" class="q-mr-sm" data-testid="testModeBadge" :label="$tr('тестовий режим')">
          <q-tooltip>{{ $tr('Прямий вхід без identity (Stand:LoginEnabled). Лише для стенду.') }}</q-tooltip>
        </q-badge>
        <medlink-hint text="Вхід і профіль — Identity МедЛінк" :detail="$tr('Особу визначає токен Identity (sub → співробітник).')" />
        <q-btn v-if="hasActiveUser" flat no-caps dense class="header-user" data-testid="headerUser">
          <q-avatar color="primary" text-color="white" size="28px" icon="person" class="q-mr-sm" />
          <div class="column items-start no-wrap text-left" style="line-height: 1.1">
            <div class="text-weight-bold ellipsis" style="font-size: 13px; max-width: 200px">{{ userName }}</div>
            <div class="text-caption text-grey-7 ellipsis" style="font-size: 11px; max-width: 200px">{{ profileLabel }}</div>
          </div>
          <q-menu anchor="bottom right" self="top right">
            <q-list style="min-width: 260px">
              <q-item>
                <q-item-section avatar><q-icon name="badge" /></q-item-section>
                <q-item-section>
                  <q-item-label>{{ user.employeeCaption || userName }}</q-item-label>
                  <q-item-label caption>{{ user.profileCaption }}</q-item-label>
                  <q-item-label caption v-if="user.organizationCaption">{{ user.organizationCaption }}</q-item-label>
                </q-item-section>
              </q-item>
              <q-separator />
              <profiles-menu />
              <q-item v-if="standRoleSwitch" clickable data-testid="switchRole" @click="loadStandUsers">
                <q-item-section side class="q-pl-sm"><q-icon name="swap_horiz" /></q-item-section>
                <q-item-section>{{ $tr('Змінити роль') }} <q-badge color="amber-8" text-color="white" :label="$tr('тестовий режим')" /></q-item-section>
                <q-menu anchor="top left" self="top right">
                  <q-list style="min-width: 280px; max-height: 50vh" class="scroll">
                    <q-item v-if="!standUserList.length"><q-item-section><q-spinner-dots color="primary" /></q-item-section></q-item>
                    <q-item v-for="u in standUserList" :key="u.employeeId" clickable v-close-popup :data-testid="'switch-role-' + u.employeeId" @click="switchRole(u)">
                      <q-item-section>
                        <q-item-label>{{ u.name }}</q-item-label>
                        <q-item-label caption>{{ (u.roles || []).map(roleTitle).join(', ') }}</q-item-label>
                      </q-item-section>
                    </q-item>
                  </q-list>
                </q-menu>
              </q-item>
              <q-item clickable v-close-popup :to="{ name: 'lab-my-settings' }" data-testid="mySettings">
                <q-item-section side class="q-pl-sm"><q-icon name="tune" /></q-item-section>
                <q-item-section>{{ $t('settings.title') }}</q-item-section>
              </q-item>
              <q-item clickable v-close-popup data-testid="logout" @click="logOut">
                <q-item-section side class="q-pl-sm"><q-icon name="logout" /></q-item-section>
                <q-item-section>{{ $t('header.logout') }}</q-item-section>
              </q-item>
            </q-list>
          </q-menu>
        </q-btn>
      </q-toolbar>
    </q-header>

    <menu-drawer v-model="drawerOpen" />

    <q-page-container>
      <q-page class="q-pa-md" style="min-height: calc(100vh - 56px)">
        <api-error-banner v-if="apiOffline" offline-only @retry="refreshStatus" />
        <template v-if="showPageContent">
          <access-denied v-if="!routeIsAllowed" />
          <router-view v-else :key="$route.fullPath" />
        </template>
        <div v-else class="text-center q-pa-xl" data-testid="authInProgress">
          <q-spinner-dots color="primary" size="3em" />
          <div class="text-subtitle2 text-uppercase q-mt-sm">{{ $tr('Триває процес авторизації') }}</div>
        </div>
      </q-page>
    </q-page-container>
  </q-layout>
</template>

<script>
import { mapState, mapGetters } from 'vuex';
import MenuDrawer from '../../components/baseElements/menuDrawer.vue';
import ProfilesMenu from '../../components/baseElements/profilesMenu.vue';
import AccessDenied from '../../components/common/AccessDenied.vue';
import EhealthSessionChip from '../../components/common/EhealthSessionChip.vue';
import MedlinkHint from '../../components/medlink-shell/MedlinkHint.vue';
import MedlinkShell from '../../components/medlink-shell/MedlinkShell.vue';
import { routeAllowed } from '../../utils/menuAccess';
import authLayoutMixin from '../../mixins/authLayoutMixin';
import { ROLE } from '../../utils/statuses';
import { getOperationAccessLevel } from '../../services/securityService';
import uiPreferences from '../../services/uiPreferences';
import { directLoginEnabled, canSwitchRole, standUsers, switchStandRole } from '../../boot/stand-auth';

const STAND_ROLE_TITLES = {
  LAB_ADMIN: 'Адміністратор лабораторії', LAB_DOCTOR: 'Лікар-лаборант / завідувач КДЛ', PATHOLOGIST: 'Лікар-патологоанатом', LAB_TECHNICIAN: 'Фельдшер-лаборант',
  HISTOTECHNICIAN: 'Лаборант-гістолог', PHLEBOTOMIST: 'Медсестра пункту забору', SENIOR_NURSE: 'Старша медсестра', COURIER: "Кур'єр", LOGISTICS_MAN: 'Логіст',
  REGISTRAR: 'Реєстратор', PATHOLOGY_REGISTRAR: 'Реєстратор прийому патоморфології', FINANCIER: 'Фінансист',
  LAB_HEAD: 'Завідувач лабораторії', QUALITY_MANAGER: 'Менеджер якості', BACTERIOLOGIST: 'Лікар-бактеріолог', AUDITOR: 'Аудитор'
};

export default {
  name: 'BaseLayout',
  components: { MenuDrawer, ProfilesMenu, AccessDenied, EhealthSessionChip, MedlinkHint, MedlinkShell },
  mixins: [authLayoutMixin],
  data () {
    return {
      drawerOpen: this.$q.screen.gt.sm,
      barcodeQuery: '',
      barcodeSearching: false,
      standUserList: []
    };
  },
  computed: {
    ...mapState('laboratory', ['apiOffline']),
    ...mapGetters('laboratory', ['panicCount', 'gatewayOnline', 'gatewayTotal', 'gatewayConnectorsOnline', 'gatewayConnectorsTotal', 'lockoutCount']),
    ...mapGetters('context', ['labName', 'currentRoleLabel', 'organizationName']),
    standTestMode () { return directLoginEnabled(); },
    standRoleSwitch () { return canSwitchRole(); },
    canReadResults () { return getOperationAccessLevel(this.$store.state.context.rights, 'ResultsRead') > 0; },
    canSeeEhealthSession () { return getOperationAccessLevel(this.$store.state.context.rights, 'EhealthRead') > 0; },
    routeIsAllowed () { return routeAllowed(this.$route && this.$route.name, this.$store.state.context.rights, this.$store.getters['context/modules'], this.user); },
    profileLabel () {
      const role = this.currentRoleLabel;
      return [this.user && this.user.profileCaption, role].filter(Boolean).join(' · ');
    },
    gatewayLabel () {
      if (this.apiOffline) return this.$tr('немає зв’язку');
      if (!this.gatewayTotal) return this.$tr('не налаштовано');
      return this.$tr('Онлайн ({0}/{1})', [this.gatewayOnline, this.gatewayTotal]);
    },
    gatewayClass () {
      if (this.apiOffline || (!this.gatewayOnline && this.gatewayTotal)) return 'header-chip--bad';
      if (!this.gatewayTotal) return 'header-chip--muted';
      return this.gatewayOnline === this.gatewayTotal ? 'header-chip--ok' : 'header-chip--warn';
    }
  },
  created () {
    this.onAuthCreated().then(userInfo => {
      if (!userInfo) return;
      this.loadUiPreferences();
      this.$store.dispatch('context/init');
      this.$store.dispatch('laboratory/startPolling');
    });
  },
  mounted () {
    this.onAuthMounted();
  },
  beforeDestroy () {
    this.$store.dispatch('laboratory/stopPolling');
  },
  methods: {
    toggleDrawer () { this.drawerOpen = !this.drawerOpen; },
    /** «Змінити роль» (лише прямий вхід стенду): підвантажує співробітників і перемикає сеанс без виходу. */
    loadStandUsers () {
      if (this.standUserList.length) return;
      standUsers().then(list => { this.standUserList = list; }).catch(() => this.$q.notify({ type: 'negative', message: this.$tr('Не вдалося отримати список співробітників') }));
    },
    switchRole (u) {
      switchStandRole(u.employeeId).catch(() => this.$q.notify({ type: 'negative', message: this.$tr('Не вдалося змінити роль') }));
    },
    roleTitle (code) { return STAND_ROLE_TITLES[code] || code; },
    /** Перемикач UA/EN у шапці: зберігає мову як особисте налаштування (FR-TND-011/012). */
    switchLocale (locale) {
      uiPreferences.set('locale', locale).catch(() => this.$q.notify({ type: 'negative', message: this.$t('settings.saveError') }));
    },
    /** Особисті налаштування з сервера; початкова сторінка застосовується один раз за сесію входу. */
    async loadUiPreferences () {
      await uiPreferences.load();
      const target = uiPreferences.state.startPage;
      let done = false;
      try { done = window.sessionStorage.getItem('medlink.lis.startPageApplied') === '1'; } catch (e) { /* сховище недоступне */ }
      if (done) return;
      try { window.sessionStorage.setItem('medlink.lis.startPageApplied', '1'); } catch (e) { /* сховище недоступне */ }
      const atRoot = this.$route.name === 'lab-dashboard';
      if (atRoot && target && target !== 'lab-dashboard' && this.$router.resolve({ name: target }).route.name === target) {
        this.$router.replace({ name: target }).catch(() => {});
      }
    },
    roleLabel (role) { return ROLE[role] || ''; },
    refreshStatus () {
      this.$store.dispatch('laboratory/refreshStatus');
      this.$store.dispatch('context/init');
    },
    async searchBarcode () {
      const q = (this.barcodeQuery || '').trim();
      if (!q) return;
      this.barcodeSearching = true;
      try {
        const order = await this.$api.orderByBarcode(q);
        if (order && order.id) {
          this.$router.push({ name: 'lab-order-card', params: { id: order.id }, query: { barcode: q } });
          this.barcodeQuery = '';
          return;
        }
        this.$q.notify({ type: 'warning', message: this.$tr('Пробірку {0} не знайдено', [q]) });
      } catch (e) {
        if (e.apiStatus === 404) {
          // Спробувати як номер замовлення
          try {
            const res = await this.$api.getOrders({ search: q, pageSize: 1 });
            const items = Array.isArray(res) ? res : (res && res.items) || [];
            if (items.length) {
              this.$router.push({ name: 'lab-order-card', params: { id: items[0].id } });
              this.barcodeQuery = '';
              return;
            }
          } catch (e2) { /* ignore */ }
          this.$q.notify({ type: 'warning', message: this.$tr('Пробірку або замовлення «{0}» не знайдено', [q]) });
        } else {
          this.$q.notify({ type: 'negative', message: e.userMessage || this.$tr('Помилка пошуку') });
        }
      } finally {
        this.barcodeSearching = false;
      }
    }
  }
};
</script>

<style lang="stylus">
.header-barcode
  width 270px
  .q-field__control
    height 36px
  .q-field__marginal
    height 36px
.header-user
  min-width 200px
  max-width 290px
@media (max-width: 1100px)
  .header-barcode
    width 190px
</style>
