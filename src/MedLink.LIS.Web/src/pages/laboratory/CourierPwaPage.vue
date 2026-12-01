<template>
  <div class="courier-pwa-page" data-testid="courierPwaPage">
    <page-header :title="$tr('Кур\'єр: сканування передач')" icon="fas fa-mobile-alt" :breadcrumbs="[{ label: $tr('Логістика'), to: { name: 'lab-logistics' } }, { label: $tr('Сканування кур\'єра') }]">
      <q-chip dense square :color="online ? 'green-1' : 'orange-2'" data-testid="onlineChip">{{ online ? $tr('Є зв\'язок') : $tr('Офлайн') }}</q-chip>
    </page-header>

    <div v-if="routes.length" class="medlink-card q-pa-md q-mb-sm" data-testid="myRoutes">
      <div class="text-subtitle2">{{ $tr('Мої маршрути') }}</div>
      <q-list dense separator>
        <q-item v-for="r in routes" :key="r.id">
          <q-item-section>
            <q-item-label>{{ r.code }} · {{ r.name }}</q-item-label>
            <q-item-label caption>{{ r.points.map(p => p.departmentName).join(' → ') }}</q-item-label>
            <q-item-label v-for="m in r.manifests" :key="m.id" caption>{{ m.manifestNumber }} · {{ m.origin }} → {{ m.destination }}</q-item-label>
          </q-item-section>
          <q-item-section v-for="m in r.manifests.slice(0, 1)" :key="m.id" side><q-btn flat dense color="primary" icon="input" :label="$tr('Обрати')" @click="code = m.manifestNumber" /></q-item-section>
        </q-item>
      </q-list>
    </div>

    <div class="medlink-card q-pa-md q-mb-sm">
      <barcode-scanner class="q-mb-sm" :label="$tr('Скануйте штрихкод')" @scan="onScanned" />
      <div class="row q-col-gutter-sm items-end">
        <div class="col-12 col-md-4"><q-input v-model="code" dense outlined :label="$tr('Штрихкод / номер маніфесту')" data-guide-id="pwa-code" data-testid="pwaCode" @keyup.enter="scan" /></div>
        <div class="col-6 col-md-3"><q-select v-model="action" :options="actions" emit-value map-options dense outlined :label="$tr('Дія')" data-guide-id="pwa-action" /></div>
        <div class="col-6 col-md-2"><q-input v-model="temperature" type="number" step="0.1" dense outlined label="t°, °C" data-guide-id="pwa-temp" /></div>
        <div class="col-12 col-md-3 text-right"><q-btn unelevated color="primary" icon="qr_code_scanner" :label="$tr('Зафіксувати')" :disable="!code" data-guide-id="pwa-scan" data-testid="pwaScan" @click="scan" /></div>
      </div>
    </div>

    <div class="medlink-card q-pa-md q-mb-sm">
      <div class="row items-center">
        <div class="col text-subtitle2">{{ $tr('У черзі на синхронізацію:') }} <b data-testid="pwaQueue">{{ queue.length }}</b></div>
        <q-btn flat dense color="primary" icon="cloud_upload" :label="$tr('Синхронізувати')" :disable="!queue.length" :loading="syncing" data-guide-id="pwa-sync" data-testid="pwaSync" @click="sync" />
      </div>
      <q-list v-if="queue.length" dense separator>
        <q-item v-for="e in queue" :key="e.clientEventId"><q-item-section>{{ actionLabel(e.action) }} · {{ e.code }} · {{ time(e.scannedAt) }}<span v-if="e.latitude != null"> · {{ e.latitude.toFixed(4) }}, {{ e.longitude.toFixed(4) }}</span></q-item-section></q-item>
      </q-list>
    </div>

    <div class="medlink-card">
      <div class="q-pa-sm text-subtitle2">{{ $tr('Журнал сканувань') }}</div>
      <q-table :data="history" :columns="columns" row-key="id" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Сканувань ще немає')" data-testid="scansTable" />
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { registerPwa } from '../../utils/pwa';
import { formatDateTime } from '../../utils/format';
import { idbAll, idbDelete, idbSet, deviceId, migrateLocalQueue } from '../../utils/offlineStore';

const KEY = 'lis.courierQueue.v1';
const uid = () => (window.crypto && window.crypto.randomUUID ? window.crypto.randomUUID().replace(/-/g, '') : (Date.now().toString(16) + Math.random().toString(16).slice(2, 18)).padEnd(16, '0'));
const KIND = 'courier-scan';
const ACTIONS = { PICKUP: _tr('Забрав'), STOP: _tr('Зупинка'), ARRIVAL: _tr('Передав у лабораторію') };

export default {
  name: 'CourierPwaPage',
  mixins: [apiMixin],
  data () {
    return {
      code: '', action: 'PICKUP', temperature: '', queue: [], routes: [], history: [], syncing: false, online: navigator.onLine,
      actions: Object.keys(ACTIONS).map(k => ({ value: k, label: ACTIONS[k] })),
      columns: [
        { name: 'scannedAt', label: _tr('Час'), field: r => formatDateTime(r.scannedAt), align: 'left' },
        { name: 'action', label: _tr('Дія'), field: r => ACTIONS[r.action] || r.action, align: 'left' },
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left' },
        { name: 'result', label: _tr('Результат'), field: r => (r.result === 'OK' ? _tr('Прийнято') : _tr('Відхилено')), align: 'left' },
        { name: 'message', label: _tr('Повідомлення'), field: r => r.message || '—', align: 'left' }
      ]
    };
  },
  async created () {
    registerPwa();
    await migrateLocalQueue(KEY);
    await this.loadQueue();
    this.loadRoutes();
    this.loadHistory();
    window.addEventListener('online', this.onOnline);
    window.addEventListener('offline', this.onOffline);
  },
  beforeDestroy () {
    window.removeEventListener('online', this.onOnline);
    window.removeEventListener('offline', this.onOffline);
  },
  methods: {
    async loadQueue () { this.queue = (await idbAll('queue')).filter(q => q.kind === KIND).sort((a, b) => (a.scannedAt || '').localeCompare(b.scannedAt || '')); },
    async loadRoutes () { this.routes = (await this.callApi(() => this.$api.courierMyRoutes(), { silent: true, loading: false })) || []; },
    onScanned (c) { this.code = c; this.scan(); },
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
      if (!this.code.trim()) return;
      const ev = { kind: KIND, clientEventId: uid(), code: this.code.trim(), action: this.action, scannedAt: new Date().toISOString(), temperature: this.temperature === '' ? undefined : Number(this.temperature), ...(pos || {}) };
      await idbSet('queue', ev.clientEventId, ev);
      await this.loadQueue();
      this.code = ''; this.temperature = '';
      if (this.online) await this.sync();
    },
    async sync () {
      if (!this.queue.length) return;
      this.syncing = true;
      try {
        const dev = await deviceId();
        const sent = this.queue.slice();
        const res = await this.callApi(() => this.$api.courierSync({ deviceId: dev, events: sent.map(({ kind, ...e }) => e) }), { loading: false, silent: true });
        if (res) {
          // кожна подія має відповідь (OK / DUPLICATE / REJECTED) — черга очищається; відхилені видно в журналі з причиною
          for (const e of sent) await idbDelete('queue', e.clientEventId);
          await this.loadQueue();
          if (res.rejected) this.$q.notify({ type: 'warning', message: _tr('Відхилено подій: {0}. Причини — в журналі', [res.rejected]) });
          else this.$q.notify({ type: 'positive', message: _tr('Синхронізовано: {0}', [res.accepted]) });
          this.loadHistory();
        }
      } finally { this.syncing = false; }
    },
    async loadHistory () { this.history = (await this.callApi(() => this.$api.courierScans(), { silent: true })) || []; }
  }
};
</script>
