<template>
  <div class="row items-center no-wrap">
    <div class="header-chip cursor-pointer" :class="chipClass" data-testid="ehealthChip" @click="start">
      <span class="ehealth-dot" :class="state === 'active' ? 'ehealth-dot--ok' : 'ehealth-dot--bad'" data-testid="ehealthDot" />
      <span class="gt-sm" data-testid="ehealthChipLabel">АВТОРИЗАЦІЯ E-HEALTH</span>
      <medlink-hint text="Сесія ЄСОЗ і підпис КЕП — сервіс МІС" detail="Вхід у ЄСОЗ, токени та КЕП виконує eHealth-проксі МедЛінк; лабораторія токена не бачить." />
      <q-tooltip>{{ state === 'active' ? 'ЄСОЗ: авторизовано' : 'ЄСОЗ: немає токена — натисніть, щоб увійти' }}</q-tooltip>
    </div>

    <q-dialog v-model="dlg">
      <q-card style="width: 460px" data-testid="ehealthLoginDialog">
        <q-card-section class="text-subtitle1 text-weight-bold">Авторизація E-Health</q-card-section>

        <q-card-section v-if="state === 'active'" class="q-pt-none">
          <div class="row items-center no-wrap q-gutter-sm">
            <span class="ehealth-dot ehealth-dot--ok" />
            <span>ЄСОЗ: авторизовано</span>
          </div>
          <div class="text-caption text-grey-7 q-mt-xs">Вхід підтверджено eHealth-проксі. Для відправки звіту підпишіть його КЕП.</div>
        </q-card-section>

        <q-card-section v-else class="q-pt-none">
          <div v-if="waiting" class="row items-center no-wrap q-gutter-sm" data-testid="ehealthWaiting">
            <q-spinner size="18px" color="primary" />
            <span>Очікуємо підтвердження входу в ЄСОЗ…</span>
          </div>
          <template v-else>
            <div class="text-body2">Щоб працювати з ЄСОЗ, увійдіть у свій обліковий запис.</div>
            <div class="text-caption text-grey-7 q-mt-xs">Відкриється сторінка ЄСОЗ. Після входу ви повернетесь у лабораторію на ту саму сторінку.</div>
            <div v-if="status.simulated" class="text-caption text-grey-7 q-mt-xs">Тестовий режим: сторінка ЄСОЗ не відкривається, вхід виконується автоматично.</div>
            <div v-if="status.simulated && status.testCertificate" class="text-caption bg-grey-2 q-pa-sm rounded-borders q-mt-sm" data-testid="ehealthTestCertificate">
              Тестовий сертифікат КЕП: <b>{{ status.testCertificate.name }}</b><br>ДРФО {{ status.testCertificate.drfo }} · {{ status.testCertificate.certSerial }}
            </div>
            <div v-if="status.detail" class="text-caption text-orange-9 q-mt-sm">{{ status.detail }}</div>
            <div v-else-if="status.loginAvailable === false" class="text-caption text-orange-9 q-mt-sm">Вхід ще не налаштовано: не задано адресу сторінки авторизації ЄСОЗ.</div>
          </template>
        </q-card-section>

        <q-card-actions align="right">
          <q-btn v-if="state === 'active' && canLogout" flat color="negative" :label="$tr('Вийти з ЄСОЗ')" :loading="busy" data-testid="ehealthSignOut" @click="doLogout" />
          <q-btn v-if="state === 'active' && canRefresh" flat :label="$tr('Оновити сесію')" :loading="busy" data-testid="ehealthRefresh" @click="doRefresh" />
          <q-space />
          <q-btn flat label="Закрити" v-close-popup data-testid="ehealthClose" @click="stopWaiting" />
          <q-btn v-if="state !== 'active' && !waiting && canAuth" data-guide-id="orders-esoz-login" unelevated color="primary" icon="login" label="Увійти" :loading="busy" :disable="status.loginAvailable === false" data-testid="ehealthSignIn" @click="doLogin" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { describeApiError } from '../../services/http';
import { getOperationAccessLevel } from '../../services/securityService';
import MedlinkHint from '../medlink-shell/MedlinkHint.vue';

const RETURN_KEY = 'ehealthReturn';
const POLL_MS = 2000;
const POLL_LIMIT = 90;

export default {
  name: 'EhealthSessionChip',
  components: { MedlinkHint },
  data () {
    return { status: {}, dlg: false, busy: false, waiting: false, timer: null, poll: null, polls: 0 };
  },
  computed: {
    state () { return this.status.state || 'none'; },
    chipClass () { return this.state === 'active' ? 'header-chip--ok' : 'header-chip--bad'; },
    rights () { return this.$store.state.context.rights; },
    canAuth () { return getOperationAccessLevel(this.rights, 'EhealthSessionLink') > 0 && getOperationAccessLevel(this.rights, 'EhealthSessionCallback') > 0; },
    canRefresh () { return getOperationAccessLevel(this.rights, 'EhealthSessionRefresh') > 0; },
    canLogout () { return getOperationAccessLevel(this.rights, 'EhealthSessionLogout') > 0; }
  },
  created () {
    this.refresh();
    this.timer = setInterval(this.refresh, 60000);
    window.addEventListener('message', this.onWindowMessage);
  },
  beforeDestroy () {
    clearInterval(this.timer);
    this.stopWaiting();
    window.removeEventListener('message', this.onWindowMessage);
  },
  methods: {
    onWindowMessage (event) {
      if (event.origin !== window.location.origin) return;
      const data = event.data || {};
      if (data.type !== 'ehealth-auth-complete') return;
      this.stopWaiting();
      this.dlg = false;
      this.refresh();
      this.$q.notify({ type: 'positive', message: this.$t('Ehealth.Authorized'), timeout: 4000 });
    },
    async refresh () {
      try { this.status = await this.$api.ehealthSession(); } catch (e) { this.status = {}; }
      if (this.waiting && this.state === 'active') this.stopWaiting();
    },
    start () {
      if (this.state === 'active') { this.dlg = true; this.refresh(); return; }
      this.doLogin();
    },
    stopWaiting () {
      this.waiting = false;
      this.polls = 0;
      clearInterval(this.poll);
      this.poll = null;
    },
    rememberReturn () {
      try { sessionStorage.setItem(RETURN_KEY, this.$route.fullPath); } catch (e) { }
    },
    async doLogin () {
      this.busy = true;
      this.dlg = true;
      try {
        this.rememberReturn();
        const link = await this.$api.ehealthAuthLink({ returnUrl: this.$route.fullPath });
        if (link.simulated) { await this.$api.ehealthAuthCallback({ code: link.code }); await this.refresh(); return; }
        if (!link.url) throw new Error('Адреса входу в ЄСОЗ порожня');
        const popup = window.open(link.url, 'ehealthAuth', 'width=520,height=720');
        if (!popup) throw new Error('Браузер заблокував вікно входу в ЄСОЗ');
        this.waiting = true;
        this.polls = 0;
        this.poll = setInterval(this.checkAuth, POLL_MS);
        const closed = setInterval(() => {
          if (popup.closed) {
            clearInterval(closed);
            if (this.state !== 'active') this.stopWaiting();
          }
        }, 800);
      } catch (e) {
        this.waiting = false;
        this.$q.notify({ type: 'negative', message: describeApiError(e).message || e.message, timeout: 6000 });
      } finally { this.busy = false; }
    },
    async checkAuth () {
      if (++this.polls > POLL_LIMIT) { this.stopWaiting(); return; }
      await this.refresh();
      if (this.state === 'active') this.$q.notify({ type: 'positive', message: 'ЄСОЗ: авторизовано', timeout: 4000 });
    },
    async run (fn, ok) {
      this.busy = true;
      try {
        await fn();
        if (ok) this.$q.notify({ type: 'positive', message: ok });
        await this.refresh();
      } catch (e) {
        this.$q.notify({ type: 'negative', message: describeApiError(e).message, timeout: 5000 });
      } finally { this.busy = false; }
    },
    doRefresh () { return this.run(() => this.$api.ehealthRefresh(), 'Сесію ЄСОЗ оновлено'); },
    doLogout () { return this.run(async () => { await this.$api.ehealthLogout(); this.dlg = false; }, 'Ви вийшли з ЄСОЗ'); }
  }
};
</script>
