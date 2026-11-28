<template>
  <div class="downtime-page" data-testid="downtimePage">
    <page-header :title="$tr('Простій ЛІС')" icon="fas fa-plug" :subtitle="$tr('СОП і паперові форми, резервні штрихкоди, офлайн-реєстрація пункту забору, звірка після відновлення')" :breadcrumbs="[{ label: $tr('Простій') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary" @input="reload">
      <q-tab name="forms" icon="description" :label="$tr('СОП і форми')" data-guide-id="downtime-tab-forms" data-testid="tab-forms" />
      <q-tab name="ranges" icon="qr_code_2" :label="$tr('Резервні штрихкоди')" data-guide-id="downtime-tab-ranges" data-testid="tab-ranges" />
      <q-tab name="offline" icon="cloud_off" :label="$tr('Офлайн-реєстрація')" data-guide-id="downtime-tab-offline" data-testid="tab-offline" />
      <q-tab name="after" icon="fact_check" :label="$tr('Після простою')" data-guide-id="downtime-tab-after" data-testid="tab-after" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <!-- СОП і форми -->
      <q-tab-panel name="forms" class="q-pa-none">
        <div class="medlink-card q-pa-md q-mb-sm" data-testid="sopCard">
          <div class="text-subtitle2">{{ $tr('СОП «Робота при недоступності ЛІС»') }}</div>
          <div v-if="overview && overview.sops && overview.sops.length">
            <div v-for="s in overview.sops" :key="s.id" class="q-mt-xs"><q-icon name="rule" class="q-mr-xs" />{{ s.code }} — {{ s.title }}</div>
          </div>
          <q-banner v-else-if="overview" dense class="bg-orange-1 text-deep-orange-9 q-mt-sm">{{ overview.sopHint || $tr('СОП не зареєстровано в реєстрі СОП') }}</q-banner>
        </div>
        <div class="medlink-card q-pa-md">
          <div class="text-subtitle2 q-mb-sm">{{ $tr('Порожні паперові форми (друк заздалегідь)') }}</div>
          <div class="row q-gutter-sm">
            <q-btn unelevated color="primary" icon="print" :label="$tr('Направлення')" data-guide-id="downtime-form-referral" data-testid="formReferral" @click="openForm('referral')" />
            <q-btn unelevated color="primary" icon="print" :label="$tr('Журнал реєстрації')" data-guide-id="downtime-form-registration" @click="openForm('registration-journal')" />
            <q-btn unelevated color="primary" icon="print" :label="$tr('Журнал результатів')" data-guide-id="downtime-form-results" @click="openForm('results-journal')" />
          </div>
        </div>
      </q-tab-panel>

      <!-- Резервні штрихкоди -->
      <q-tab-panel name="ranges" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-4"><q-select v-model="range.divisionId" :options="pointOptions" emit-value map-options dense outlined :label="$tr('Пункт забору')" data-guide-id="downtime-range-point" data-testid="rangePoint" /></div>
          <div class="col-6 col-md-2"><q-input v-model.number="range.count" type="number" dense outlined :label="$tr('Кількість')" data-guide-id="downtime-range-count" /></div>
          <div class="col-6 col-md-2"><q-input v-model="range.prefix" dense outlined :label="$tr('Префікс')" maxlength="4" /></div>
          <div class="col-12 col-md-2"><q-input v-model="range.issuedTo" dense outlined :label="$tr('Видано кому')" /></div>
          <div class="col-12 col-md-2 text-right"><q-btn unelevated color="primary" icon="add" :label="$tr('Видати')" :disable="!range.divisionId" :loading="saving" data-guide-id="downtime-range-issue" data-testid="rangeIssue" @click="issueRange" /></div>
        </div>
        <div class="medlink-card">
          <q-table :data="ranges" :columns="rangeColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Діапазонів ще не видано')" data-testid="rangesTable">
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn flat dense round size="sm" icon="print" color="primary" :aria-label="$tr('Друк наклейок')" data-guide-id="downtime-range-labels" @click="openLabels(props.row)"><q-tooltip>{{ $tr('Друк наклейок') }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="lock" color="negative" :aria-label="$tr('Закрити діапазон')" :disable="props.row.status === 'CLOSED'" @click="closeRange(props.row)"><q-tooltip>{{ $tr('Закрити діапазон') }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Офлайн-реєстрація -->
      <q-tab-panel name="offline" class="q-pa-none">
        <div class="medlink-card q-pa-md q-mb-sm">
          <div class="row items-center">
            <div class="col">
              <div class="text-subtitle2">{{ $tr('Офлайн-черга цього пристрою:') }} <b data-testid="queueCount">{{ queue.length }}</b></div>
              <div class="text-caption text-grey-7">{{ $tr('Реєстрації з резервними штрихкодами зберігаються в браузері й надсилаються пакетом, коли є зв\'язок. Повторна синхронізація не створює дублікатів.') }}</div>
            </div>
            <q-btn unelevated color="primary" icon="cloud_upload" :label="$tr('Синхронізувати')" :disable="!queue.length" :loading="syncing" data-guide-id="downtime-sync" data-testid="syncBtn" @click="sync" />
          </div>
          <div class="row q-col-gutter-sm q-mt-sm items-end">
            <div class="col-12 col-md-3"><q-input v-model="offline.patientId" dense outlined :label="$tr('ID пацієнта')" data-guide-id="downtime-offline-patient" /></div>
            <div class="col-12 col-md-3"><q-input v-model="offline.testIds" dense outlined :label="$tr('Коди досліджень (через кому)')" data-guide-id="downtime-offline-tests" /></div>
            <div class="col-12 col-md-3"><q-input v-model="offline.barcodes" dense outlined :label="$tr('Резервні штрихкоди (через кому)')" data-guide-id="downtime-offline-barcodes" /></div>
            <div class="col-12 col-md-3"><q-input v-model="offline.collectedAt" type="datetime-local" dense outlined :label="$tr('Фактичний час забору')" data-guide-id="downtime-offline-collected" /></div>
            <div class="col-12 text-right"><q-btn unelevated color="secondary" icon="playlist_add" :label="$tr('Додати в чергу')" :disable="!offlineValid" data-guide-id="downtime-offline-add" data-testid="queueAdd" @click="addToQueue" /></div>
          </div>
          <q-list v-if="queue.length" dense separator class="q-mt-sm">
            <q-item v-for="q in queue" :key="q.clientId"><q-item-section>{{ q.order.patientId }} · {{ q.order.testIds.join(', ') }} · {{ q.order.backdated.reserveBarcodes.join(', ') }}</q-item-section><q-item-section side><q-btn flat dense round size="sm" icon="close" :aria-label="$tr('Прибрати з черги')" @click="removeFromQueue(q)" /></q-item-section></q-item>
          </q-list>
        </div>
        <div class="medlink-card">
          <div class="q-pa-sm text-subtitle2">{{ $tr('Журнал синхронізації й конфлікти') }} <span v-if="syncSummary" class="text-caption text-grey-7">{{ $tr('· усього {0}, відкритих конфліктів {1}', [syncSummary.total, syncSummary.openConflicts]) }}</span></div>
          <q-table :data="syncRows" :columns="syncColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Подій синхронізації ще немає')" data-testid="syncTable">
            <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="props.row.status === 'OK' ? 'green-1' : props.row.resolvedAt ? 'grey-3' : 'orange-2'">{{ statusLabel(props.row) }}</q-chip></q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn v-if="props.row.status !== 'OK' && !props.row.resolvedAt" flat dense size="sm" color="primary" :label="$tr('Повторити')" data-guide-id="downtime-resolve-retry" @click="resolveRetry(props.row)" />
                <q-btn v-if="props.row.status !== 'OK' && !props.row.resolvedAt" flat dense size="sm" color="negative" :label="$tr('Закрити')" data-guide-id="downtime-resolve-dismiss" @click="resolveDismiss(props.row)" />
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Після простою -->
      <q-tab-panel name="after" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-3"><q-input v-model="incident.startedAt" type="datetime-local" dense outlined :label="$tr('Початок простою')" data-guide-id="downtime-incident-start" data-testid="incStart" /></div>
          <div class="col-12 col-md-3"><q-input v-model="incident.endedAt" type="datetime-local" dense outlined :label="$tr('Відновлення роботи')" data-guide-id="downtime-incident-end" /></div>
          <div class="col-12 col-md-4"><q-input v-model="incident.reason" dense outlined :label="$tr('Причина')" data-guide-id="downtime-incident-reason" /></div>
          <div class="col-12 col-md-2 text-right"><q-btn unelevated color="primary" icon="add" :label="$tr('Створити')" :disable="!incident.startedAt" data-guide-id="downtime-incident-add" data-testid="incAdd" @click="createIncident" /></div>
        </div>
        <div class="medlink-card q-mb-sm">
          <q-table :data="incidents" :columns="incidentColumns" row-key="id" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Інцидентів простою ще немає')" data-testid="incidentsTable">
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn flat dense size="sm" color="primary" :label="$tr('Звірка')" data-guide-id="downtime-open-reconciliation" @click="openReconciliation(props.row)" /></q-td></template>
          </q-table>
        </div>
        <div v-if="rec" class="medlink-card q-pa-md" data-testid="reconciliation">
          <div class="text-subtitle2">{{ $tr('Звірка: {0} хв простою', [rec.summary.durationMinutes]) }}</div>
          <div class="q-my-sm">{{ $tr('Результатів з буфера коннектора:') }} <b>{{ rec.summary.bufferedResults }}</b> {{ $tr('· замовлень заднім числом:') }} <b>{{ rec.summary.backdatedOrders }}</b> {{ $tr('· неприв\'язаних результатів:') }} <b>{{ rec.summary.unmatchedResults }}</b> {{ $tr('(відкритих {0})', [rec.summary.unmatchedOpen]) }}</div>
          <q-list v-if="rec.backdatedOrders.length" dense bordered separator class="q-mb-sm">
            <q-item v-for="o in rec.backdatedOrders" :key="o.id"><q-item-section>{{ o.orderNumber }} · {{ o.patientName }} · {{ o.barcodes.join(', ') }}</q-item-section></q-item>
          </q-list>
          <div v-if="rec.incident.status !== 'RECONCILED'" class="row q-col-gutter-sm items-center">
            <div class="col"><q-input v-model="reconcileNote" dense outlined :label="$tr('Примітка до звірки')" data-guide-id="downtime-reconcile-note" /></div>
            <div class="col-auto"><q-btn unelevated color="positive" icon="done_all" :label="$tr('Позначити «звірено»')" :loading="saving" data-guide-id="downtime-reconcile" data-testid="reconcileBtn" @click="reconcile" /></div>
          </div>
          <q-chip v-else dense square color="green-1">{{ $tr('Звірено {0}', [fmt(rec.incident.reconciledAt)]) }}</q-chip>
        </div>
      </q-tab-panel>
    </q-tab-panels>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { registerPwa } from '../../utils/pwa';
import { formatDateTime } from '../../utils/format';

const QUEUE_KEY = 'lis.offlineQueue.v1';
const uid = () => (window.crypto && window.crypto.randomUUID ? window.crypto.randomUUID().replace(/-/g, '') : (Date.now().toString(16) + Math.random().toString(16).slice(2, 18)).padEnd(16, '0'));
const readQueue = () => { try { return JSON.parse(localStorage.getItem(QUEUE_KEY) || '[]'); } catch (e) { return []; } };
const writeQueue = q => { try { localStorage.setItem(QUEUE_KEY, JSON.stringify(q)); } catch (e) { /* сховище недоступне — черга лише в пам'яті */ } };
const CONFLICTS = { REFERRAL_USED: _tr('Направлення вже використано'), BARCODE_IN_USE: _tr('Штрихкод зайнято'), PATIENT_ID_MISMATCH: _tr('Невідповідність ідентифікації'), OTHER: _tr('Інша помилка') };

export default {
  name: 'DowntimePage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'forms', overview: null, ranges: [], points: [], saving: false, syncing: false,
      range: { divisionId: null, count: 100, prefix: 'R', issuedTo: '' },
      queue: readQueue(), offline: { patientId: '', testIds: '', barcodes: '', collectedAt: '' }, syncRows: [], syncSummary: null,
      incidents: [], incident: { startedAt: '', endedAt: '', reason: '' }, rec: null, reconcileNote: '',
      rangeColumns: [
        { name: 'divisionName', label: _tr('Пункт'), field: 'divisionName', align: 'left' },
        { name: 'first', label: _tr('Від'), field: 'first', align: 'left' },
        { name: 'last', label: _tr('До'), field: 'last', align: 'left' },
        { name: 'used', label: _tr('Використано'), field: r => _tr('{0} з {1}', [r.used, r.count]), align: 'left' },
        { name: 'issuedTo', label: _tr('Видано'), field: r => r.issuedTo || '—', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: r => (r.status === 'CLOSED' ? _tr('Закрито') : _tr('Діє')), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      syncColumns: [
        { name: 'receivedAt', label: _tr('Надійшло'), field: r => formatDateTime(r.receivedAt), align: 'left' },
        { name: 'orderNumber', label: _tr('Замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'message', label: _tr('Повідомлення'), field: r => r.message || '—', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      incidentColumns: [
        { name: 'startedAt', label: _tr('Початок'), field: r => formatDateTime(r.startedAt), align: 'left' },
        { name: 'endedAt', label: _tr('Кінець'), field: r => (r.endedAt ? formatDateTime(r.endedAt) : _tr('триває')), align: 'left' },
        { name: 'reason', label: _tr('Причина'), field: r => r.reason || '—', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: r => (r.status === 'RECONCILED' ? _tr('Звірено') : _tr('Відкрито')), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    pointOptions () { return this.points.map(p => ({ label: p.name, value: p.divisionId })); },
    offlineValid () { return this.offline.patientId && this.offline.testIds && this.offline.barcodes && this.offline.collectedAt; }
  },
  created () { registerPwa(); this.reload(); },
  methods: {
    fmt: formatDateTime,
    statusLabel (r) { return r.status === 'OK' ? _tr('Зареєстровано') : r.resolvedAt ? _tr('Закрито') : (CONFLICTS[r.conflictCode] || _tr('Конфлікт')); },
    async reload () {
      if (this.tab === 'forms') this.overview = await this.callApi(() => this.$api.downtimeOverview());
      if (this.tab === 'ranges') {
        const [ranges, points] = await Promise.all([this.callApi(() => this.$api.reserveRanges()), this.callApi(() => this.$api.collectionPoints(), { silent: true })]);
        this.ranges = ranges || []; this.points = points || [];
      }
      if (this.tab === 'offline') {
        this.syncRows = (await this.callApi(() => this.$api.offlineSyncList({}))) || [];
        this.syncSummary = await this.callApi(() => this.$api.offlineSyncSummary(), { silent: true });
      }
      if (this.tab === 'after') this.incidents = (await this.callApi(() => this.$api.downtimeIncidents())) || [];
    },
    openForm (kind) { window.open(this.$api.absoluteUrl(`/downtime/forms/${kind}`), '_blank'); },
    async issueRange () {
      this.saving = true;
      try { await this.callApi(() => this.$api.issueReserveRange({ ...this.range, prefix: this.range.prefix || undefined }), { success: _tr('Діапазон видано'), loading: false }); } finally { this.saving = false; }
      this.reload();
    },
    openLabels (r) { window.open(this.$api.absoluteUrl(`/downtime/reserve-ranges/${r.id}/labels`), '_blank'); },
    async closeRange (r) { await this.callApi(() => this.$api.closeReserveRange(r.id), { success: _tr('Діапазон закрито') }); this.reload(); },
    addToQueue () {
      const split = s => String(s).split(',').map(x => x.trim()).filter(Boolean);
      this.queue.push({
        clientId: uid(),
        order: { patientId: this.offline.patientId.trim(), testIds: split(this.offline.testIds), backdated: { collectedAt: new Date(this.offline.collectedAt).toISOString(), reserveBarcodes: split(this.offline.barcodes), reason: _tr('Введено після простою ЛІС') } }
      });
      writeQueue(this.queue);
      this.offline = { patientId: '', testIds: '', barcodes: '', collectedAt: '' };
    },
    removeFromQueue (q) { this.queue = this.queue.filter(x => x.clientId !== q.clientId); writeQueue(this.queue); },
    async sync () {
      this.syncing = true;
      try {
        const res = await this.callApi(() => this.$api.offlineSync({ deviceId: 'web-' + (navigator.userAgent || '').length, items: this.queue.map(q => ({ clientId: q.clientId, order: q.order })) }), { loading: false });
        if (res) {
          // у черзі лишаються лише події, які сервер не прийняв (мережева помилка залишає все; конфлікти потрапляють у журнал)
          this.queue = [];
          writeQueue(this.queue);
          this.$q.notify({ type: res.conflicts ? 'warning' : 'positive', message: _tr('Прийнято {0}, дублікатів {1}, конфліктів {2}', [res.accepted, res.duplicates, res.conflicts]) });
          this.reload();
        }
      } finally { this.syncing = false; }
    },
    async resolveRetry (row) { await this.callApi(() => this.$api.offlineSyncResolve(row.id, { action: 'RETRY', order: row.payload }), { success: _tr('Повторну реєстрацію виконано') }); this.reload(); },
    resolveDismiss (row) {
      this.$q.dialog({ title: _tr('Закрити конфлікт'), message: _tr('Поясніть, чому запис не реєструється'), prompt: { model: '', type: 'text' }, cancel: true }).onOk(async note => {
        await this.callApi(() => this.$api.offlineSyncResolve(row.id, { action: 'DISMISS', note }), { success: _tr('Конфлікт закрито') });
        this.reload();
      });
    },
    async createIncident () {
      const iso = v => (v ? new Date(v).toISOString() : null);
      await this.callApi(() => this.$api.createDowntimeIncident({ startedAt: iso(this.incident.startedAt), endedAt: iso(this.incident.endedAt), reason: this.incident.reason }), { success: _tr('Інцидент створено') });
      this.incident = { startedAt: '', endedAt: '', reason: '' };
      this.reload();
    },
    async openReconciliation (row) { this.rec = await this.callApi(() => this.$api.downtimeReconciliation(row.id)); },
    async reconcile () {
      this.saving = true;
      try { await this.callApi(() => this.$api.reconcileDowntime(this.rec.incident.id, { note: this.reconcileNote }), { success: _tr('Звірено; запис у журналі невідповідностей створено'), loading: false }); } finally { this.saving = false; }
      this.rec = await this.callApi(() => this.$api.downtimeReconciliation(this.rec.incident.id));
      this.reload();
    }
  }
};
</script>
