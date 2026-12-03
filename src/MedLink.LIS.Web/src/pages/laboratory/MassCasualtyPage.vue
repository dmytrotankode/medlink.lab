<template>
  <!-- Масове надходження постраждалих: тимчасові картки, CITO-панель «Травма», етикетки пачкою, черга з таймерами, ідентифікація -->
  <div data-testid="massCasualtyPage">
    <page-header :title="$tr('Масове надходження')" icon="fas fa-ambulance" :breadcrumbs="[{ label: $tr('Масове надходження') }]">
      <q-toggle v-model="includeClosed" dense :label="$tr('Показати завершені')" class="q-mr-md" @input="load" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" class="q-mr-sm" @click="load" />
      <q-btn v-if="canPanel" flat dense color="primary" icon="tune" :label="$tr('Склад панелі')" class="q-mr-sm" @click="openPanel" />
      <q-btn unelevated color="negative" icon="add" :label="$tr('Зареєструвати постраждалих')" data-testid="massRegister" @click="openRegister" />
    </page-header>

    <div class="row q-gutter-sm q-mb-sm">
      <q-chip square color="grey-2" text-color="grey-9" icon="badge">{{ $tr('Тимчасові картки:') }} <b class="q-ml-xs">{{ queue.activeCards || 0 }}</b></q-chip>
      <q-chip square color="orange-1" text-color="orange-10" icon="bolt">{{ $tr('В роботі:') }} <b class="q-ml-xs">{{ queue.open || 0 }}</b></q-chip>
      <q-chip square :color="queue.withCritical ? 'red-1' : 'grey-2'" :text-color="queue.withCritical ? 'red-9' : 'grey-8'" icon="warning">{{ $tr('З критичними:') }} <b class="q-ml-xs">{{ queue.withCritical || 0 }}</b></q-chip>
    </div>

    <q-table :data="queue.items || []" :columns="columns" row-key="orderId" dense flat bordered :pagination="{ rowsPerPage: 0 }" hide-pagination
             :no-data-label="$tr('Тимчасових карток немає')" :loading="loading" data-testid="massQueue">
      <template v-slot:body-cell-caption="props">
        <q-td :props="props">
          <div class="text-weight-medium">{{ props.row.caption }}</div>
          <div class="text-caption text-grey-7">{{ genderText(props.row.gender) }}<span v-if="props.row.approxAge !== null && props.row.approxAge !== undefined"> · ≈{{ props.row.approxAge }} {{ $tr('р.') }}</span></div>
        </q-td>
      </template>
      <template v-slot:body-cell-orderNumber="props">
        <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary mono">{{ props.row.orderNumber }}</router-link></q-td>
      </template>
      <template v-slot:body-cell-elapsed="props">
        <q-td :props="props"><span :class="timerClass(props.row)" class="mono text-weight-bold">{{ elapsed(props.row) }}</span></q-td>
      </template>
      <template v-slot:body-cell-stage="props">
        <q-td :props="props"><q-badge :color="stageColor(props.row.stage)" :label="stageText(props.row.stage)" /></q-td>
      </template>
      <template v-slot:body-cell-progress="props">
        <q-td :props="props">
          {{ $tr('{0}/{1} з результатом · {2} верифіковано', [props.row.resulted, props.row.tests, props.row.verified]) }}
          <q-badge v-if="props.row.critical" color="negative" class="q-ml-xs" :label="$tr('критичних: {0}', [props.row.critical])" />
        </q-td>
      </template>
      <template v-slot:body-cell-actions="props">
        <q-td :props="props" class="text-right">
          <q-btn flat dense round icon="print" :title="$tr('Етикетки')" @click="printLabels([props.row.orderId])" />
          <q-btn flat dense color="primary" icon="how_to_reg" :label="$tr('Ідентифікувати')" @click="openIdentify(props.row)" />
        </q-td>
      </template>
    </q-table>

    <!-- реєстрація -->
    <q-dialog v-model="register.open">
      <q-card style="min-width: 520px; max-width: 92vw">
        <q-card-section class="text-h6">{{ $tr('Реєстрація постраждалих') }}</q-card-section>
        <q-card-section class="q-pt-none">
          <div class="row q-col-gutter-sm items-center q-mb-sm">
            <q-input v-model.number="register.count" type="number" dense outlined :min="1" :max="50" :label="$tr('Кількість')" class="col-4" @input="resizeVictims" />
            <div class="col text-caption text-grey-7">{{ $tr('Панель: {0}', [panel.name || $tr('Травма')]) }}</div>
          </div>
          <div class="victims">
            <div v-for="(v, i) in register.victims" :key="i" class="row q-col-gutter-sm items-center q-mb-xs">
              <div class="col-1 text-grey-7">{{ i + 1 }}</div>
              <q-btn-toggle v-model="v.gender" class="col-6" dense unelevated toggle-color="primary" :options="genderOptions" />
              <q-input v-model.number="v.approxAge" type="number" dense outlined :min="0" :max="120" :label="$tr('Вік ≈')" class="col-4" />
            </div>
          </div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="negative" :label="$tr('Зареєструвати і друкувати етикетки')" :loading="saving" data-testid="massRegisterConfirm" @click="doRegister" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- етикетки пачки після реєстрації -->
    <labels-dialog v-model="labelsOpen" batch :labels="batchLabels" :loading="labelsLoading" @closed="load" @printed="load" />

    <!-- ідентифікація -->
    <q-dialog v-model="identify.open">
      <q-card style="min-width: 520px; max-width: 92vw">
        <q-card-section class="text-h6">{{ $tr('Ідентифікація: {0}', [identify.row && identify.row.caption]) }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-tabs v-model="identify.mode" dense align="left" class="text-primary q-mb-sm">
            <q-tab name="existing" :label="$tr('Наявна картка')" />
            <q-tab name="new" :label="$tr('Нова картка')" />
          </q-tabs>
          <div v-if="identify.mode === 'existing'">
            <q-select v-model="identify.target" :options="identify.options" option-label="label" option-value="id" use-input fill-input hide-selected dense outlined
                      input-debounce="300" :label="$tr('ПІБ, телефон або номер картки')" @filter="searchPatients">
              <template v-slot:no-option><q-item><q-item-section class="text-grey">{{ $tr('Нічого не знайдено') }}</q-item-section></q-item></template>
            </q-select>
          </div>
          <div v-else class="row q-col-gutter-sm">
            <q-input v-model="identify.patient.lastName" dense outlined :label="$tr('Прізвище')" class="col-6" />
            <q-input v-model="identify.patient.firstName" dense outlined :label="$tr('Ім\'я')" class="col-6" />
            <q-input v-model="identify.patient.middleName" dense outlined :label="$tr('По батькові')" class="col-6" />
            <q-input v-model="identify.patient.birthDate" type="date" dense outlined stack-label :label="$tr('Дата народження')" class="col-6" />
            <q-btn-toggle v-model="identify.patient.gender" class="col-12" dense unelevated toggle-color="primary" :options="genderOptions.filter(o => o.value !== 'U')" />
          </div>
          <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Замовлення й результати тимчасової картки перейдуть до обраної картки.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Об\'єднати')" :loading="saving" :disable="!identifyReady" @click="doIdentify" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- склад панелі -->
    <q-dialog v-model="panelDialog">
      <q-card style="min-width: 520px; max-width: 92vw">
        <q-card-section class="text-h6">{{ $tr('Склад панелі «{0}»', [panel.name || $tr('Травма')]) }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-select v-model="panelCodes" :options="panelOptions" option-label="label" option-value="value" emit-value map-options multiple use-chips use-input
                    dense outlined input-debounce="0" :label="$tr('Показники')" @filter="filterPanel" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!panelCodes.length" @click="savePanel" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime, formatTime, downloadBlob } from '../../utils/format';
import { getOperationAccessLevel } from '../../services/securityService';
import LabelsDialog from '../../components/common/LabelsDialog.vue';

const STAGES = {
  WAITING: { label: 'Очікує забору', color: 'grey-7' },
  COLLECTED: { label: 'Взято', color: 'blue-7' },
  RECEIVED: { label: 'У лабораторії', color: 'indigo-7' },
  RESULTS: { label: 'Є результати', color: 'teal-7' },
  DONE: { label: 'Завершено', color: 'positive' }
};

export default {
  name: 'MassCasualtyPage',
  mixins: [apiMixin],
  components: { LabelsDialog },
  data () {
    return {
      labelsOpen: false, labelsLoading: false, batchLabels: [],
      queue: {},
      includeClosed: false,
      tick: Date.now(),
      skew: 0,
      timer: null,
      clock: null,
      saving: false,
      panel: {},
      panelDialog: false,
      panelCodes: [],
      panelOptions: [],
      register: { open: false, count: 5, victims: [] },
      identify: { open: false, row: null, mode: 'existing', target: null, options: [], patient: { lastName: '', firstName: '', middleName: '', birthDate: '', gender: 'M' } },
      genderOptions: [
        { value: 'M', label: _tr('Чоловік') },
        { value: 'F', label: _tr('Жінка') },
        { value: 'U', label: _tr('Невідомо') }
      ],
      columns: [
        { name: 'temporaryNumber', label: _tr('№'), field: 'temporaryNumber', align: 'left', classes: 'mono' },
        { name: 'caption', label: _tr('Постраждалий'), field: 'caption', align: 'left' },
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'registeredAt', label: _tr('Зареєстровано'), field: 'registeredAt', align: 'left', format: v => formatTime(v) },
        { name: 'elapsed', label: _tr('Минуло'), field: 'elapsedMinutes', align: 'left' },
        { name: 'stage', label: _tr('Етап'), field: 'stage', align: 'left' },
        { name: 'progress', label: _tr('Показники'), field: 'tests', align: 'left' },
        { name: 'actions', label: '', field: 'orderId', align: 'right' }
      ]
    };
  },
  computed: {
    canPanel () { return getOperationAccessLevel(this.$store.state.context.rights, 'MassCasualtyPanelEdit') > 0; },
    identifyReady () {
      if (!this.identify.row) return false;
      if (this.identify.mode === 'existing') return !!(this.identify.target && this.identify.target.id);
      return !!(this.identify.patient.lastName && this.identify.patient.firstName);
    }
  },
  created () {
    this.load();
    this.callApi(() => this.$api.massCasualtyPanel(), { silent: true }).then(p => { if (p) this.panel = p; });
    this.clock = setInterval(() => { this.tick = Date.now(); }, 1000);
  },
  beforeDestroy () { clearTimeout(this.timer); clearInterval(this.clock); },
  methods: {
    fmt (v) { return formatDateTime(v); },
    genderText (g) { return g === 'M' ? _tr('чоловік') : g === 'F' ? _tr('жінка') : _tr('стать невідома'); },
    stageText (s) { return _tr((STAGES[s] || STAGES.WAITING).label); },
    stageColor (s) { return (STAGES[s] || STAGES.WAITING).color; },
    minutes (row) { return Math.max(0, (this.tick + this.skew - new Date(row.registeredAt).getTime()) / 60000); },
    elapsed (row) {
      const total = Math.floor(this.minutes(row) * 60);
      const h = Math.floor(total / 3600);
      const m = Math.floor((total % 3600) / 60);
      const s = total % 60;
      const pad = n => String(n).padStart(2, '0');
      return h ? `${h}:${pad(m)}:${pad(s)}` : `${pad(m)}:${pad(s)}`;
    },
    timerClass (row) {
      if (row.stage === 'DONE') return 'text-positive';
      const m = this.minutes(row);
      return m >= 60 ? 'text-negative' : m >= 30 ? 'text-orange-9' : 'text-grey-9';
    },
    async load () {
      clearTimeout(this.timer);
      const res = await this.callApi(() => this.$api.massCasualtyQueue(this.includeClosed || undefined), { silent: true });
      if (res) {
        this.queue = res;
        if (res.now) this.skew = new Date(res.now).getTime() - Date.now();
      }
      this.timer = setTimeout(() => this.load(), 15000);
    },
    openRegister () {
      this.register.count = 5;
      this.register.victims = [];
      this.resizeVictims();
      this.register.open = true;
    },
    resizeVictims () {
      const n = Math.max(1, Math.min(50, Number(this.register.count) || 1));
      while (this.register.victims.length < n) this.register.victims.push({ gender: 'U', approxAge: null });
      this.register.victims.splice(n);
    },
    async doRegister () {
      this.saving = true;
      try {
        const victims = this.register.victims.map(v => ({ gender: v.gender, approxAge: v.approxAge === '' || v.approxAge === null ? null : Number(v.approxAge) }));
        const res = await this.callApi(() => this.$api.massCasualtyRegister({ victims }));
        if (!res) return;
        this.register.open = false;
        this.$q.notify({ type: 'positive', message: _tr('Зареєстровано постраждалих: {0}', [res.count]) });
        await this.showBatchLabels(res.items.map(i => i.orderId));
        this.load();
      } finally { this.saving = false; }
    },
    /** Етикетки пачки показуються в діалозі (штрихкод, номер «Невідомий …»), друк — кнопкою «Друкувати». */
    async showBatchLabels (orderIds) {
      this.batchLabels = []; this.labelsLoading = true; this.labelsOpen = true;
      try {
        const lists = await Promise.all(orderIds.map(id => this.$api.orderLabels(id)));
        this.batchLabels = lists.reduce((all, res) => all.concat(Array.isArray(res) ? res : (res && res.items) || []), []);
      } catch (e) { this.labelsOpen = false; this.notifyError(e); } finally { this.labelsLoading = false; }
    },
    async printLabels (orderIds) {
      const blob = await this.callApi(() => this.$api.massCasualtyLabels(orderIds));
      if (blob) downloadBlob(blob, 'etykety.pdf');
    },
    openIdentify (row) {
      this.identify = { open: true, row, mode: 'existing', target: null, options: [], patient: { lastName: '', firstName: '', middleName: '', birthDate: '', gender: row.gender === 'F' ? 'F' : 'M' } };
    },
    searchPatients (val, update, abort) {
      if (!val || val.length < 2) { abort(); return; }
      this.$api.searchPatients(val).then(res => {
        const list = Array.isArray(res) ? res : (res && res.items) || [];
        update(() => {
          this.identify.options = list
            .filter(p => p.id !== this.identify.row.patientId && !/^Невідом/.test(p.lastName || p.caption || ''))
            .map(p => ({ id: p.id, label: [p.caption || [p.lastName, p.firstName, p.middleName].filter(Boolean).join(' '), p.birthDate ? formatDateTime(p.birthDate).slice(0, 10) : ''].filter(Boolean).join(' · ') }));
        });
      }).catch(() => abort());
    },
    async doIdentify () {
      this.saving = true;
      try {
        const body = this.identify.mode === 'existing'
          ? { targetPatientId: this.identify.target.id }
          : { newPatient: { ...this.identify.patient, birthDate: this.identify.patient.birthDate || null } };
        const res = await this.callApi(() => this.$api.massCasualtyIdentify(this.identify.row.patientId, body));
        if (!res) return;
        this.identify.open = false;
        this.$q.notify({ type: 'positive', message: _tr('Картки об\'єднано') });
        this.load();
      } finally { this.saving = false; }
    },
    async openPanel () {
      const p = await this.callApi(() => this.$api.massCasualtyPanel());
      if (!p) return;
      this.panel = p;
      this.panelCodes = (p.tests || []).map(t => t.code);
      this.allPanelOptions = (p.available || []).map(t => ({ value: t.code, label: (t.name || t.code) }));
      this.panelOptions = this.allPanelOptions;
      this.panelDialog = true;
    },
    filterPanel (val, update) {
      update(() => {
        const q = (val || '').toLowerCase();
        this.panelOptions = q ? this.allPanelOptions.filter(o => `${o.label} ${o.value}`.toLowerCase().includes(q)) : this.allPanelOptions;
      });
    },
    async savePanel () {
      this.saving = true;
      try {
        const p = await this.callApi(() => this.$api.massCasualtySavePanel({ testCodes: this.panelCodes }));
        if (p) { this.panel = p; this.panelDialog = false; }
      } finally { this.saving = false; }
    }
  }
};
</script>

<style scoped>
.victims { max-height: 50vh; overflow-y: auto; }
</style>
