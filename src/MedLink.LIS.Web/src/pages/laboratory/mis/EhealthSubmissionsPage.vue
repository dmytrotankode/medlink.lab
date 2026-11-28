<template>
  <div data-testid="ehealthSubmissionsPage">
    <page-header :title="$tr('Відправка в ЄСОЗ')" icon="fas fa-cloud-upload-alt" :breadcrumbs="[{ label: $tr('Відправка в ЄСОЗ') }]">
      <q-badge v-if="mode" :color="mode === 'LIVE' ? 'deep-orange-6' : 'grey-7'" :label="mode === 'LIVE' ? $tr('Бойовий режим') : $tr('Тестовий режим')" class="q-mr-sm" data-testid="ehealthMode">
        <q-tooltip>{{ mode === 'LIVE' ? $tr('Звіти передаються в реальний ЄСОЗ') : $tr('Звіти не передаються в реальний ЄСОЗ') }}</q-tooltip>
      </q-badge>
      <q-btn v-if="mode && mode !== 'LIVE' && canRunNow" flat dense color="primary" icon="play_arrow" :label="$tr('Обробити зараз')" :loading="running" class="q-mr-sm" data-testid="ehealthRunNow" @click="runNow">
        <q-tooltip>{{ $tr('Запустити обробку черги відправки зараз') }}</q-tooltip>
      </q-btn>
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-testid="ehealthRefresh" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div data-guide-id="ehealth-sign-queue" v-if="canQueue && queue" class="medlink-card q-pa-sm q-mb-sm" data-testid="ehealthSignQueue">
      <div class="row items-center q-mb-xs">
        <div class="col text-subtitle2">
          {{ $tr('Черга підпису') }}
          <q-badge color="primary" :label="queue.total" class="q-ml-xs" data-testid="ehealthQueueTotal" />
          <span class="text-caption text-grey-7 q-ml-sm">{{ $tr('виконані замовлення з кодом ЄСОЗ, ще не відправлені') }}</span>
        </div>
        <q-btn data-guide-id="ehealth-sign-batch" v-if="canSignBatch" color="primary" unelevated dense icon="draw" :label="$tr('Підписати й відправити вибрані')" :disable="!queueSelected.length" data-testid="ehealthSignBatch" @click="batchDialog = true">
          <q-tooltip>{{ $tr('Підписує вибрані замовлення і ставить їх у чергу відправки (до {0} за раз)', [queue.batchLimit]) }}</q-tooltip>
        </q-btn>
      </div>
      <ehealth-batch-sign-dialog v-if="batchDialog" :visible-dialog="batchDialog" :selected-items="queueSelected" :simulated="!!queue.simulated" @batchDialogClose="onBatchDialogClose" />
      <q-banner v-if="!queue.serverSideSigning" dense class="bg-grey-2 text-grey-8 q-mb-xs" data-testid="ehealthQueueHint">
        {{ $tr('Підпис КЕП виконується у браузері: відкрийте направлення з черги й підпишіть у картці. Пачковий підпис буде доступний після підключення бібліотеки КЕП.') }}
      </q-banner>
      <q-table :data="queue.items" :columns="queueColumns" row-key="orderId" selection="multiple" :selected.sync="queueSelected" dense flat :rows-per-page-options="[10, 25, 50]" :no-data-label="$tr('Немає виконаних замовлень, що очікують підпису')" data-testid="ehealthQueueTable">
        <template v-slot:body-cell-order="props">
          <q-td :props="props">
            <router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary">{{ props.row.orderNumber }}</router-link>
          </q-td>
        </template>
      </q-table>
    </div>

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center" data-testid="ehealthFilters">
      <div class="col-12 col-md-3">
        <q-select data-guide-id="ehealth-status" v-model="filters.status" dense outlined clearable emit-value map-options :options="statusOptions" :label="$tr('Статус')" data-testid="ehealthStatusFilter" />
      </div>
      <div class="col-6 col-md-2"><q-input v-model="filters.from" dense outlined type="date" stack-label :label="$tr('Дата з')" data-testid="ehealthDateFrom" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filters.to" dense outlined type="date" stack-label :label="$tr('Дата по')" data-testid="ehealthDateTo" /></div>
      <div class="col-12 col-md-5">
        <q-input v-model="filters.search" dense outlined clearable debounce="400" :label="$tr('№ направлення або пацієнт')" data-testid="ehealthSearch">
          <template v-slot:prepend><q-icon name="search" /></template>
        </q-input>
      </div>
    </div>

    <div class="medlink-card">
      <q-table data-guide-id="ehealth-table" :data="rows" :columns="columns" row-key="key" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]" :no-data-label="$tr('Задач немає')" data-testid="ehealthTable">
        <template v-slot:body-cell-order="props">
          <q-td :props="props">
            <router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary" :data-testid="`ehealthOrderLink-${props.row.key}`">{{ props.row.orderNumber }}</router-link>
          </q-td>
        </template>
        <template v-slot:body-cell-status="props">
          <q-td :props="props">
            <q-badge data-guide-id="ehealth-status-badge" :color="color(props.row.status)" :label="props.row.statusLabel" :data-testid="`ehealthStatus-${props.row.key}`" />
          </q-td>
        </template>
        <template v-slot:body-cell-error="props">
          <q-td data-guide-id="ehealth-error-col" :props="props" class="text-negative text-caption" style="max-width: 360px; white-space: normal" :data-testid="`ehealthError-${props.row.key}`">{{ props.row.lastError }}</q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right">
            <q-btn data-guide-id="ehealth-retry" v-if="props.row.canRetry && canRetryTask" flat dense size="sm" color="primary" icon="replay" :label="$tr('Повторити')" :data-testid="`ehealthRetry-${props.row.key}`" @click="retry(props.row)" />
            <q-btn data-guide-id="ehealth-cancel" v-if="props.row.canCancel && canCancelTask" flat dense size="sm" color="negative" icon="close" :label="$tr('Скасувати')" :data-testid="`ehealthCancel-${props.row.key}`" @click="cancel(props.row)" />
            <q-btn data-guide-id="ehealth-sign" v-if="props.row.notSent && canSubmit" flat dense size="sm" color="primary" icon="draw" :label="$tr('Підписати в картці')" :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" :data-testid="`ehealthOpen-${props.row.key}`">
              <q-tooltip>{{ $tr('Відкрити направлення {0} для підпису й відправки', [props.row.orderNumber]) }}</q-tooltip>
            </q-btn>
            <span v-else-if="props.row.notSent" class="text-caption text-grey-6">{{ $tr('Підпис — лікар-лаборант') }}</span>
          </q-td>
        </template>
      </q-table>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import EhealthBatchSignDialog from '../../../components/signing/EhealthBatchSignDialog.vue';

const COLORS = { NEW: 'primary', SENDING: 'primary', WAITING_JOB: 'primary', DONE: 'positive', FAILED: 'negative', DEAD: 'grey-8', NOT_SENT: 'grey-6' };

export default {
  name: 'EhealthSubmissionsPage',
  components: { EhealthBatchSignDialog },
  mixins: [apiMixin],
  data () {
    return {
      rows: [], mode: '', running: false, queue: null, queueSelected: [], batchDialog: false,
      queueColumns: [
        { name: 'order', label: _tr('Направлення в лабораторії'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'released', label: _tr('Виконано'), field: r => (r.releasedAt ? this.$options.filters.datetime(r.releasedAt) : ''), align: 'left', sortable: true },
        { name: 'days', label: _tr('Очікує, діб'), field: 'waitingDays', align: 'right', sortable: true },
        { name: 'status', label: _tr('Стан відправки'), field: 'ehealthLabel', align: 'left' },
        { name: 'problems', label: _tr('Зауваження'), field: r => (r.problems || []).join('; '), align: 'left' }
      ], pagination: { rowsPerPage: 25 },
      filters: { status: null, from: '', to: '', search: '' },
      statusOptions: [
        { value: 'NOT_SENT', label: _tr('Не надіслано') }, { value: 'NEW', label: _tr('У черзі') }, { value: 'SENDING', label: _tr('Відправляється') }, { value: 'WAITING_JOB', label: _tr('Очікує обробки в ЄСОЗ') },
        { value: 'DONE', label: _tr('Виконано') }, { value: 'FAILED', label: _tr('Помилка') }, { value: 'DEAD', label: _tr('Зупинено') }
      ],
      columns: [
        { name: 'order', label: _tr('Направлення в лабораторії'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'referral', label: _tr('Електронне направлення'), field: r => r.referralNumber || '—', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'kind', label: _tr('Дія'), field: 'kindLabel', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' },
        { name: 'attempts', label: _tr('Спроби'), field: r => r.attempts || '', align: 'right' },
        { name: 'next', label: _tr('Наступна спроба'), field: r => (r.nextAttemptAt ? this.$options.filters.datetime(r.nextAttemptAt) : ''), align: 'left' },
        { name: 'job', label: _tr('Номер завдання'), field: r => (r.jobId ? r.jobId.slice(0, 10) : ''), align: 'left', classes: 'mono text-caption' },
        { name: 'error', label: _tr('Остання помилка'), field: 'lastError', align: 'left' },
        { name: 'actions', label: '', field: 'key' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canSubmit () { return getOperationAccessLevel(this.rights, 'EhealthReportSubmit') > 0; },
    canQueue () { return getOperationAccessLevel(this.rights, 'EhealthRead') > 0 && this.canSubmit; },
    canSignBatch () { return getOperationAccessLevel(this.rights, 'EhealthSignQueuePrepare') > 0 && getOperationAccessLevel(this.rights, 'EhealthSignQueueSubmit') > 0; },
    canRetryTask () { return getOperationAccessLevel(this.rights, 'EhealthOutboxTaskRetry') > 0; },
    canCancelTask () { return getOperationAccessLevel(this.rights, 'EhealthOutboxTaskCancel') > 0; },
    canRunNow () { return getOperationAccessLevel(this.rights, 'EhealthOutboxRun') > 0; }
  },
  watch: { filters: { deep: true, handler () { this.load(); } } },
  created () { this.load(); },
  methods: {
    color (s) { return COLORS[s] || 'grey-6'; },
    async load () {
      const f = this.filters;
      const r = await this.callApi(() => this.$api.ehealthSubmissions({ status: f.status, from: f.from, to: f.to, search: f.search }));
      if (!r) return;
      this.mode = r.mode || '';
      this.loadQueue();
      const notSent = (r.notSent || []).map(o => ({
        key: `ns-${o.id}`, orderId: o.id, orderNumber: o.orderNumber, patientName: o.patientName, kindLabel: _tr('Відправка звіту'), status: 'NOT_SENT', statusLabel: _tr('Не надіслано'), notSent: true
      }));
      this.rows = [...notSent, ...this.asList(r).map(x => ({ ...x, key: x.id }))];
    },
    async loadQueue () {
      if (!this.canQueue) return;
      try {
        this.queue = await this.$api.ehealthSignQueue({ from: this.filters.from, to: this.filters.to, search: this.filters.search });
        const ids = new Set((this.queue.items || []).map(i => i.orderId));
        this.queueSelected = this.queueSelected.filter(s => ids.has(s.orderId));
      } catch (e) {
        this.queue = null;
      }
    },
    onBatchDialogClose (started) {
      this.batchDialog = false;
      if (started) {
        this.queueSelected = [];
        this.load();
      }
    },
    async retry (row) {
      try {
        await this.$api.ehealthRetryTask(row.id);
        this.notifyOk(_tr('Задачу повернуто в чергу'));
      } catch (e) {
        this.notifyError(e);
        if (e.apiStatus === 401 || e.apiStatus === 403) this.$root.$emit('ehealth-login');
      }
      this.load();
    },
    cancel (row) {
      this.$q.dialog({ title: _tr('Скасувати відправку?'), message: _tr('Підписаний звіт збережеться, відправити його можна повторно кнопкою «Повторити».'), cancel: _tr('Не скасовувати'), ok: _tr('Скасувати відправку'), persistent: true })
        .onOk(async () => {
          try {
            await this.$api.ehealthCancelTask(row.id);
            this.notifyOk(_tr('Задачу скасовано'));
          } catch (e) {
            this.notifyError(e);
          }
          this.load();
        });
    },
    async runNow () {
      this.running = true;
      try {
        await this.$api.ehealthRunOutbox();
      } catch (e) {
        this.notifyError(e);
      } finally {
        this.running = false;
        this.load();
      }
    }
  }
};
</script>
