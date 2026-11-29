<template>
  <div class="row items-center no-wrap">
    <div class="header-chip cursor-pointer" :class="chipClass" data-testid="ehealthChip" @click="open">
      <q-icon :name="state === 'active' ? 'verified_user' : state === 'none' ? 'login' : 'shield'" size="15px" />
      <span class="gt-sm">{{ status.label || 'ЄСОЗ: не підключено' }}</span>
      <medlink-hint text="Сесія ЄСОЗ і підпис КЕП — сервіс МІС" detail="Вхід у ЄСОЗ, токени та КЕП виконує eHealth-проксі МедЛінк; лабораторія токена не бачить." />
      <q-tooltip>Сесія ЄСОЗ користувача для підпису й відправки звітів{{ status.simulated ? ' (тестовий режим: проксі імітується)' : '' }}</q-tooltip>
    </div>

    <q-dialog v-model="dlg">
      <q-card style="width: 440px" data-testid="ehealthLoginDialog">
        <q-card-section class="text-subtitle1 text-weight-bold"><q-icon name="shield" color="primary" class="q-mr-xs" />Сесія ЄСОЗ</q-card-section>

        <q-card-section v-if="state === 'active'" class="q-pt-none">
          <div><q-icon name="verified_user" color="positive" /> Ви увійшли в ЄСОЗ</div>
          <div class="text-caption text-grey-7 q-mt-xs">Токен доступу зберігає сервіс MedLink; ЛІС його не бачить. Для відправки звіту підпишіть його КЕП.</div>
        </q-card-section>

        <q-card-section v-else-if="state === 'none'" class="q-pt-none">
          <div class="text-body2">Щоб відправляти результати в ЄСОЗ, увійдіть у свій обліковий запис ЄСОЗ.</div>
          <div class="text-caption text-grey-7 q-mt-xs">Відкриється сторінка ЄСОЗ для входу; пароль вводиться лише там. Після входу ви повернетесь у ЛІС.</div>
          <div v-if="status.simulated" class="text-caption text-grey-7 q-mt-xs">Тестовий режим: сторінка ЄСОЗ не відкривається, вхід виконується автоматично.</div>
          <div v-if="status.simulated && status.testCertificate" class="text-caption bg-grey-2 q-pa-sm rounded-borders q-mt-sm">
            Тестовий сертифікат КЕП: <b>{{ status.testCertificate.name }}</b><br>ДРФО {{ status.testCertificate.drfo }} · {{ status.testCertificate.certSerial }}
          </div>
          <div v-if="status.detail" class="text-caption text-orange-9 q-mt-sm">{{ status.detail }}</div>
          <div v-else-if="status.loginAvailable === false" class="text-caption text-orange-9 q-mt-sm">Вхід ще не налаштовано: не задано адресу сторінки авторизації ЄСОЗ.</div>
        </q-card-section>

        <q-card-section v-else class="q-pt-none">
          <div class="text-negative"><q-icon name="cloud_off" /> {{ status.label }}</div>
          <div v-if="status.detail" class="text-caption text-grey-7 q-mt-xs">{{ status.detail }}</div>
        </q-card-section>

        <q-card-actions align="right">
          <q-btn v-if="state === 'active' && canLogout" flat color="negative" label="Вийти з ЄСОЗ" :loading="busy" data-testid="ehealthSignOut" @click="doLogout" />
          <q-btn v-if="state === 'active' && canRefresh" flat label="Оновити сесію" :loading="busy" data-testid="ehealthRefresh" @click="doRefresh" />
          <q-space />
          <q-btn flat label="Закрити" v-close-popup data-testid="ehealthClose" />
          <q-btn data-guide-id="orders-esoz-login" v-if="state === 'none' && canLogin" unelevated color="primary" icon="login" label="Увійти в ЄСОЗ" :loading="busy" :disable="status.loginAvailable === false" data-testid="ehealthSignIn" @click="doLogin" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { describeApiError } from '../../services/http';
import { getOperationAccessLevel } from '../../services/securityService';
import MedlinkHint from '../medlink-shell/MedlinkHint.vue';

export default {
  name: 'EhealthSessionChip',
  components: { MedlinkHint },
  data () {
    return { status: {}, dlg: false, busy: false, timer: null };
  },
  computed: {
    state () { return this.status.state || 'none'; },
    chipClass () { return this.state === 'active' ? 'header-chip--ok' : this.state === 'none' ? 'header-chip--muted' : 'header-chip--warn'; },
    rights () { return this.$store.state.context.rights; },
    canLogin () { return getOperationAccessLevel(this.rights, 'EhealthSessionLink') > 0 && getOperationAccessLevel(this.rights, 'EhealthSessionCallback') > 0; },
    canRefresh () { return getOperationAccessLevel(this.rights, 'EhealthSessionRefresh') > 0; },
    canLogout () { return getOperationAccessLevel(this.rights, 'EhealthSessionLogout') > 0; }
  },
  created () {
    this.refresh();
    this.timer = setInterval(this.refresh, 60000);
    this.$root.$on('ehealth-login', this.open);
    this.$root.$on('ehealth-refresh', this.refresh);
    window.addEventListener('message', this.onWindowMessage);
  },
  beforeDestroy () {
    clearInterval(this.timer);
    this.stopWaiting();
    this.$root.$off('ehealth-login', this.open);
    this.$root.$off('ehealth-refresh', this.refresh);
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
      this.$q.notify({ type: 'positive', message: 'ЄСОЗ: авторизовано', timeout: 4000 });
    },
    async refresh () {
      try { this.status = await this.$api.ehealthSession(); this.$root.$emit('ehealth-status', this.status); } catch (e) { this.status = {}; }
    },
    open () { this.dlg = true; this.refresh(); },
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
    doLogin () {
      return this.run(async () => {
        const link = await this.$api.ehealthAuthLink();
        if (link.simulated) { await this.$api.ehealthAuthCallback({ code: link.code }); return; }
        if (!link.url) throw new Error('Адреса входу в ЄСОЗ порожня');
        try { sessionStorage.setItem('ehealthReturn', this.$route.fullPath); } catch (e) { }
        window.location.href = link.url;
      }, null);
    },
    doRefresh () { return this.run(() => this.$api.ehealthRefresh(), 'Сесію ЄСОЗ оновлено'); },
    doLogout () { return this.run(async () => { await this.$api.ehealthLogout(); this.dlg = false; }, 'Ви вийшли з ЄСОЗ'); }
  }
};
</script>
