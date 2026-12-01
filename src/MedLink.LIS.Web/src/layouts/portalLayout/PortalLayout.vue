<template>
  <q-layout view="hHh Lpr fFf" class="portal-layout">
    <q-header class="bg-white text-dark" style="border-bottom: 1px solid #e0e0e0">
      <div class="brand-gradient-line" />
      <q-toolbar style="min-height: 52px">
        <router-link :to="{ name: 'portal-home' }" class="row items-center no-wrap text-dark" style="text-decoration: none">
          <div data-guide-id="dashboard-brand" class="brand-logo-box q-mr-sm"><q-icon name="fas fa-user-circle" size="18px" /></div>
          <div class="column">
            <div class="text-weight-bold" style="font-size: 15px; line-height: 1.1">{{ $tr('Кабінет пацієнта') }}</div>
            <div class="text-caption text-grey-7" style="font-size: 11px; line-height: 1.1">MedLink LIS · {{ labName }}</div>
          </div>
        </router-link>
        <q-space />
        <q-btn flat dense no-caps icon="open_in_new" label="MedLink - PIS" class="gt-xs" type="a" href="https://med-one.avowiz.com/login" target="_blank" rel="noopener" data-testid="openMedOnePatient"><q-tooltip>{{ $tr('Кабінет пацієнта MedOne (нова вкладка)') }}</q-tooltip></q-btn>
        <q-btn v-if="patientId" flat dense no-caps icon="list_alt" :label="$tr('Дослідження')" class="gt-xs" :to="{ name: 'portal-orders', params: { patientId } }" />
        <q-btn v-if="patientId" flat dense round icon="notifications" :to="{ name: 'portal-notifications', params: { patientId } }">
          <q-tooltip>{{ $tr('Сповіщення') }}</q-tooltip>
        </q-btn>
        <q-btn v-if="byAccessCode" flat dense no-caps icon="logout" :label="$t('Portal.Login.Logout')" data-testid="portalLogout" @click="logoutPatient" />
        <q-btn v-else-if="showPageContent" flat dense round icon="science" :to="{ name: 'lab-dashboard' }"><q-tooltip>{{ $tr('До робочого місця лабораторії') }}</q-tooltip></q-btn>
      </q-toolbar>
    </q-header>

    <q-page-container>
      <q-page class="q-pa-md portal-page">
        <api-error-banner v-if="apiOffline" offline-only @retry="retry" />
        <router-view v-if="isLogin || byAccessCode || showPageContent" :key="$route.fullPath" />
        <div v-else class="text-center q-pa-xl" data-testid="authInProgress">
          <q-spinner-dots color="primary" size="3em" />
          <div class="text-subtitle2 text-uppercase q-mt-sm">{{ $tr('Триває процес авторизації') }}</div>
        </div>
      </q-page>
    </q-page-container>

    <q-footer class="bg-transparent text-grey-6 text-center q-pa-sm" style="font-size: 11px">
      {{ $tr('ТОВ «МедЛінк» © 2026 · результати відповідають підписаному бланку лабораторії') }}
    </q-footer>
  </q-layout>
</template>

<script>
import authLayoutMixin from '../../mixins/authLayoutMixin';
import { rememberPortalAccess, portalAccessToken, forgetPortalAccess } from '../../services/portalAccess';

export default {
  name: 'PortalLayout',
  mixins: [authLayoutMixin],
  data () {
    const patientId = this.$route.params.patientId || null;
    const token = this.$route.query.access;
    if (patientId && token) rememberPortalAccess(patientId, token);
    return { byAccessCode: !!(patientId && portalAccessToken(patientId)), staffAuthStarted: false };
  },
  computed: {
    patientId () { return this.$route.params.patientId || null; },
    isLogin () { return this.$route.name === 'portal-home'; },
    apiOffline () { return this.$store.state.laboratory.apiOffline; },
    labName () { return this.$store.getters['context/labName']; }
  },
  watch: {
    patientId (id) {
      this.byAccessCode = !!(id && portalAccessToken(id));
      if (!this.byAccessCode && !this.isLogin) this.startStaffAuth();
    },
    '$route.query.access': {
      immediate: true,
      handler (token) {
        if (!token || !this.patientId) return;
        rememberPortalAccess(this.patientId, token);
        this.byAccessCode = true;
        const query = { ...this.$route.query };
        delete query.access;
        this.$router.replace({ query }).catch(() => null);
      }
    }
  },
  created () {
    if (this.byAccessCode || this.isLogin) return;
    this.startStaffAuth();
  },
  methods: {
    startStaffAuth () {
      if (this.staffAuthStarted) return;
      this.staffAuthStarted = true;
      this.onAuthCreated().then(userInfo => {
        if (userInfo) this.$store.dispatch('context/loadMe').catch(() => {});
      });
      this.$nextTick(() => this.onAuthMounted());
    },
    logoutPatient () {
      forgetPortalAccess();
      this.byAccessCode = false;
      this.$router.push({ name: 'portal-home' }).catch(() => null);
    },
    retry () { this.$router.go(0); }
  }
};
</script>

<style lang="stylus">
.portal-page
  max-width 960px
  margin 0 auto
</style>
