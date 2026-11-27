<template>
  <div class="courier-pwa-page" data-testid="courierPwaPage">
    <page-header title="Кур'єр: сканування передач" icon="fas fa-mobile-alt" subtitle="Скануйте маніфест, контейнер або пробірку; події з геоміткою й температурою зберігаються офлайн і синхронізуються автоматично" :breadcrumbs="[{ label: 'Логістика', to: { name: 'lab-logistics' } }, { label: 'Сканування кур\'єра' }]">
      <q-chip dense square :color="online ? 'green-1' : 'orange-2'" data-testid="onlineChip">{{ online ? 'Є зв\'язок' : 'Офлайн' }}</q-chip>
    </page-header>

    <div class="medlink-card q-pa-md q-mb-sm">
      <div class="row q-col-gutter-sm items-end">
        <div class="col-12 col-md-4"><q-input v-model="code" dense outlined autofocus label="Штрихкод / номер маніфесту" data-guide-id="pwa-code" data-testid="pwaCode" @keyup.enter="scan" /></div>
        <div class="col-6 col-md-3"><q-select v-model="action" :options="actions" emit-value map-options dense outlined label="Дія" data-guide-id="pwa-action" /></div>
        <div class="col-6 col-md-2"><q-input v-model="temperature" type="number" step="0.1" dense outlined label="t°, °C" data-guide-id="pwa-temp" /></div>
        <div class="col-12 col-md-3 text-right"><q-btn unelevated color="primary" icon="qr_code_scanner" label="Зафіксувати" :disable="!code" data-guide-id="pwa-scan" data-testid="pwaScan" @click="scan" /></div>
      </div>
      <div class="text-caption text-grey-7 q-mt-xs">Геомітка береться з пристрою (потрібен дозвіл браузера); без неї подія фіксується без координат.</div>
    </div>

    <div class="medlink-card q-pa-md q-mb-sm">
      <div class="row items-center">
        <div class="col text-subtitle2">У черзі на синхронізацію: <b data-testid="pwaQueue">{{ queue.length }}</b></div>
        <q-btn flat dense color="primary" icon="cloud_upload" label="Синхронізувати" :disable="!queue.length" :loading="syncing" data-guide-id="pwa-sync" data-testid="pwaSync" @click="sync" />
      </div>
      <q-list v-if="queue.length" dense separator>
        <q-item v-for="e in queue" :key="e.clientEventId"><q-item-section>{{ actionLabel(e.action) }} · {{ e.code }} · {{ time(e.scannedAt) }}<span v-if="e.latitude != null"> · {{ e.latitude.toFixed(4) }}, {{ e.longitude.toFixed(4) }}</span></q-item-section></q-item>
      </q-list>
    </div>

    <div class="medlink-card">
      <div class="q-pa-sm text-subtitle2">Журнал сканувань</div>
      <q-table :data="history" :columns="columns" row-key="id" dense flat :pagination="{ rowsPerPage: 15 }" no-data-label="Сканувань ще немає" data-testid="scansTable" />
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { registerPwa } from '../../utils/pwa';
import { formatDateTime } from '../../utils/format';

const KEY = 'lis.courierQueue.v1';
const uid = () => (window.crypto && window.crypto.randomUUID ? window.crypto.randomUUID().replace(/-/g, '') : (Date.now().toString(16) + Math.random().toString(16).slice(2, 18)).padEnd(16, '0'));
const read = () => { try { return JSON.parse(localStorage.getItem(KEY) || '[]'); } catch (e) { return []; } };
const write = q => { try { localStorage.setItem(KEY, JSON.stringify(q)); } catch (e) { /* сховище недоступне */ } };
const ACTIONS = { PICKUP: 'Забрав', STOP: 'Зупинка', ARRIVAL: 'Передав у лабораторію' };

export default {
  name: 'CourierPwaPage',
  mixins: [apiMixin],
  data () {
    return {
      code: '', action: 'PICKUP', temperature: '', queue: read(), history: [], syncing: false, online: navigator.onLine,
      actions: Object.keys(ACTIONS).map(k => ({ value: k, label: ACTIONS[k] })),
      columns: [
        { name: 'scannedAt', label: 'Час', field: r => formatDateTime(r.scannedAt), align: 'left' },
        { name: 'action', label: 'Дія', field: r => ACTIONS[r.action] || r.action, align: 'left' },
        { name: 'code', label: 'Код', field: 'code', align: 'left' },
        { name: 'result', label: 'Результат', field: r => (r.result === 'OK' ? 'Прийнято' : 'Відхилено'), align: 'left' },
        { name: 'message', label: 'Повідомлення', field: r => r.message || '—', align: 'left' }
      ]
    };
  },
  created () {
    registerPwa();
    this.loadHistory();
    window.addEventListener('online', this.onOnline);
    window.addEventListener('offline', this.onOffline);
  },
  beforeDestroy () {
    window.removeEventListener('online', this.onOnline);
    window.removeEventListener('offline', this.onOffline);
  },
  methods: {
    actionLabel (a) { return ACTIONS[a] || a; },
    time (v) { return formatDateTime(v); },
    onOnline () { this.online = true; if (this.queue.length) this.sync(); },
    onOffline () { this.online = false; },
    position () {
      return new Promise(resolve => {
        if (!navigator.geolocation) return resolve(null);
        navigator.geolocation.getCurrentPosition(p => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude, accuracyM: p.coords.accuracy }), () => resolve(null), { timeout: 4000, maximumAge: 60000 });
      });
    },
    async scan () {
      const pos = await this.position();
      const ev = { clientEventId: uid(), code: this.code.trim(), action: this.action, scannedAt: new Date().toISOString(), temperature: this.temperature === '' ? undefined : Number(this.temperature), ...(pos || {}) };
      this.queue.push(ev);
      write(this.queue);
      this.code = ''; this.temperature = '';
      if (this.online) await this.sync();
    },
    async sync () {
      if (!this.queue.length) return;
      this.syncing = true;
      try {
        const res = await this.callApi(() => this.$api.courierSync({ deviceId: 'pwa-' + (navigator.userAgent || '').length, events: this.queue }), { loading: false, silent: true });
        if (res) {
          // кожна подія має відповідь (OK / DUPLICATE / REJECTED) — черга очищається; відхилені видно в журналі з причиною
          this.queue = [];
          write(this.queue);
          if (res.rejected) this.$q.notify({ type: 'warning', message: `Відхилено подій: ${res.rejected}. Причини — в журналі` });
          else this.$q.notify({ type: 'positive', message: `Синхронізовано: ${res.accepted}` });
          this.loadHistory();
        }
      } finally { this.syncing = false; }
    },
    async loadHistory () { this.history = (await this.callApi(() => this.$api.courierScans(), { silent: true })) || []; }
  }
};
</script>
