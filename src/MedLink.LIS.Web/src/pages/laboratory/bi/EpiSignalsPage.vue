<template>
  <div data-testid="epiSignalsPage">
    <page-header :title="$tr('Епідмоніторинг')" icon="fas fa-virus" :breadcrumbs="[{ label: $tr('Мікробіологія'), to: { name: 'lab-microbiology' } }, { label: $tr('Епідмоніторинг') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn v-if="canManage" outline dense color="primary" icon="manage_search" :label="$tr('Перевірити')" @click="scan" />
      <q-btn v-if="canManage" outline dense color="secondary" icon="tune" :label="$tr('Правила')" @click="openRules" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input v-model="filters.from" dense outlined type="date" stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filters.to" dense outlined type="date" stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-12 col-md-8">
        <q-btn-toggle v-model="filters.status" dense no-caps unelevated toggle-color="primary" :options="statusOptions" @input="load" />
      </div>
    </div>

    <div class="medlink-card q-mb-md">
      <q-table :data="items" :columns="columns" dense flat row-key="id" :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Сигналів немає')" @row-click="(e, row) => openSignal(row)">
        <template v-slot:body-cell-status="props">
          <q-td :props="props"><span :class="statusClass(props.row.status)">{{ props.row.statusLabel }}</span></q-td>
        </template>
      </q-table>
    </div>

    <div class="medlink-card q-pa-md">
      <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Резистентні ізоляти за відділеннями й тижнями') }}</div>
      <bi-heat v-if="timeline.wards.length" :row-labels="timeline.wards.map(w => w.ward)" :cols="timeline.weeks.map(shortWeek)" :values="timeline.wards.map(w => w.counts.map(c => c || null))" show-values />
      <empty-state v-else :title="$tr('Резистентних ізолятів за період немає')" icon="coronavirus" />
    </div>

    <q-dialog v-model="signal.open">
      <q-card style="min-width: 720px; max-width: 95vw">
        <q-card-section class="row items-center">
          <div class="text-subtitle1 text-weight-bold">{{ signal.row && `${signal.row.phenotypeLabel} · ${signal.row.organismName} · ${signal.row.ward}` }}</div>
          <q-space />
          <q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-pt-none">
          <q-table :data="signal.isolates" :columns="isolateColumns" dense flat row-key="isolateId" hide-bottom :pagination="{ rowsPerPage: 0 }" :loading="signal.loading">
            <template v-slot:body-cell-orderNumber="props">
              <q-td :props="props"><router-link :to="{ name: 'lab-culture-card', params: { id: props.row.cultureId } }">{{ props.row.orderNumber }}</router-link></q-td>
            </template>
          </q-table>
          <q-input v-if="canManage && signal.row && signal.row.status !== 'CLOSED'" v-model="signal.note" class="q-mt-md" dense outlined autogrow :label="$tr('Висновок')" />
          <div v-else-if="signal.row && signal.row.note" class="q-mt-md">{{ signal.row.note }}</div>
        </q-card-section>
        <q-card-actions v-if="canManage && signal.row && signal.row.status !== 'CLOSED'" align="right">
          <q-btn v-if="signal.row.status === 'NEW'" flat color="primary" :label="$tr('Розглянуто')" @click="setStatus('REVIEWED')" />
          <q-btn unelevated color="primary" :label="$tr('Закрити')" :disable="!signal.note" @click="setStatus('CLOSED')" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="rules.open">
      <q-card style="min-width: 520px">
        <q-card-section class="text-subtitle1 text-weight-bold">{{ $tr('Правила сигналів') }}</q-card-section>
        <q-card-section class="q-pt-none">
          <div v-for="r in rules.items" :key="r.phenotype" class="row q-col-gutter-sm items-center q-mb-xs">
            <div class="col-4">{{ r.label }}</div>
            <div class="col-3"><q-input v-model.number="r.minIsolates" dense outlined type="number" :label="$tr('Ізолятів')" /></div>
            <div class="col-3"><q-input v-model.number="r.windowDays" dense outlined type="number" :label="$tr('Днів')" /></div>
            <div class="col-2"><q-toggle v-model="r.isActive" dense /></div>
          </div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" @click="saveRules" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { daysAgoIso, todayIso } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';
import BiHeat from '../../../components/bi/BiHeat.vue';

const dt = v => (v ? new Date(v).toLocaleDateString('uk-UA') : '—');

export default {
  name: 'EpiSignalsPage',
  components: { BiHeat },
  mixins: [apiMixin],
  data () {
    return {
      items: [], counts: {}, timeline: { weeks: [], wards: [] },
      filters: { from: daysAgoIso(89), to: todayIso(), status: '' },
      signal: { open: false, row: null, isolates: [], loading: false, note: '' },
      rules: { open: false, items: [] },
      columns: [
        { name: 'detectedAt', label: _tr('Виявлено'), field: 'detectedAt', format: dt, align: 'left', sortable: true },
        { name: 'phenotype', label: _tr('Фенотип'), field: 'phenotypeLabel', align: 'left', sortable: true },
        { name: 'organism', label: _tr('Мікроорганізм'), field: 'organismName', align: 'left', sortable: true },
        { name: 'ward', label: _tr('Відділення'), field: 'ward', align: 'left', sortable: true },
        { name: 'isolateCount', label: _tr('Пацієнтів'), field: 'isolateCount', align: 'right', sortable: true },
        { name: 'window', label: _tr('Період'), field: r => `${dt(r.windowStart)} – ${dt(r.windowEnd)}`, align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left', sortable: true }
      ],
      isolateColumns: [
        { name: 'at', label: _tr('Дата'), field: 'at', format: dt, align: 'left' },
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patient', align: 'left' },
        { name: 'specimen', label: _tr('Матеріал'), field: 'specimen', align: 'left' },
        { name: 'phenotypes', label: _tr('Фенотип'), field: r => (r.phenotypes || []).join(', '), align: 'left' }
      ]
    };
  },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'EpiSignalsManage'); },
    statusOptions () {
      const c = this.counts || {};
      const n = k => (c[k] ? ` (${c[k]})` : '');
      return [
        { value: '', label: _tr('Усі') }, { value: 'NEW', label: _tr('Нові') + n('NEW') },
        { value: 'REVIEWED', label: _tr('Розглянуті') + n('REVIEWED') }, { value: 'CLOSED', label: _tr('Закриті') + n('CLOSED') }
      ];
    }
  },
  created () { this.load(); },
  methods: {
    shortWeek (w) { return w.slice(8, 10) + '.' + w.slice(5, 7); },
    statusClass (s) { return s === 'NEW' ? 'text-negative text-weight-bold' : s === 'REVIEWED' ? 'text-warning' : 'text-grey-7'; },
    async load () {
      const f = this.filters;
      const res = await this.callApi(() => this.$api.epiSignals({ status: f.status || null, from: f.from, to: f.to }));
      if (!res) return;
      this.items = res.items || [];
      if (!f.status) this.counts = res.counts || {};
      this.timeline = res.timeline || { weeks: [], wards: [] };
    },
    async scan () {
      const res = await this.callApi(() => this.$api.epiScan());
      if (res) { this.$q.notify({ type: res.created ? 'warning' : 'positive', message: res.created ? _tr('Нових сигналів: {0}', [res.created]) : _tr('Нових сигналів немає') }); this.load(); }
    },
    async openSignal (row) {
      this.signal = { open: true, row, isolates: [], loading: true, note: row.note || '' };
      try { this.signal.isolates = await this.$api.epiSignalIsolates(row.id) || []; } finally { this.signal.loading = false; }
    },
    async setStatus (status) {
      const res = await this.callApi(() => this.$api.epiSignalStatus(this.signal.row.id, { status, note: this.signal.note || null }));
      if (res) { this.signal.open = false; this.load(); }
    },
    async openRules () {
      const res = await this.callApi(() => this.$api.epiRules());
      if (res) this.rules = { open: true, items: res.map(r => ({ ...r })) };
    },
    async saveRules () {
      const res = await this.callApi(() => this.$api.saveEpiRules(this.rules.items.map(r => ({ phenotype: r.phenotype, minIsolates: r.minIsolates, windowDays: r.windowDays, isActive: r.isActive }))));
      if (res) { this.rules.open = false; this.$q.notify({ type: 'positive', message: _tr('Правила збережено') }); }
    }
  }
};
</script>
