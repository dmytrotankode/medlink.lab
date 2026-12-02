<template>
  <div data-testid="antibiogramPage">
    <page-header :title="$tr('Антибіотикограма закладу')" icon="fas fa-th" :breadcrumbs="[{ label: $tr('Мікробіологія'), to: { name: 'lab-microbiology' } }, { label: $tr('Антибіотикограма закладу') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn outline dense color="negative" icon="picture_as_pdf" :label="$tr('PDF')" @click="$openApiFile($api.antibiogramReportUrl({ ...params, format: 'pdf' }), { download: true })" />
      <q-btn outline dense color="positive" icon="table_view" :label="$tr('XLSX')" @click="$openApiFile($api.antibiogramReportUrl({ ...params, format: 'xlsx' }), { download: true })" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input v-model="filters.from" dense outlined type="date" stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filters.to" dense outlined type="date" stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select v-model="filters.ward" dense outlined clearable :label="$tr('Відділення')" :options="wards" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select v-model="filters.specimen" dense outlined clearable :label="$tr('Матеріал')" :options="specimens" @input="load" /></div>
      <div class="col-12 col-md-2"><q-toggle v-model="filters.firstIsolate" :label="$tr('Перший ізолят')" @input="load" /></div>
    </div>

    <div v-if="data" class="row q-col-gutter-sm q-mb-md">
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Ізолятів') }}</div><div class="kpi-tile__value">{{ data.totals.isolates }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Пацієнтів') }}</div><div class="kpi-tile__value">{{ data.totals.patients }}</div></div></div>
      <div v-for="p in data.phenotypes" :key="p.code" class="col-6 col-md-2"><div class="kpi-tile kpi-tile--warning"><div class="kpi-tile__label">{{ p.label }}</div><div class="kpi-tile__value">{{ p.n }}</div></div></div>
    </div>

    <div class="medlink-card q-pa-md">
      <div class="row items-center q-mb-sm">
        <div class="text-subtitle2 text-weight-bold">{{ $tr('Чутливість, % S') }}</div>
        <q-space />
        <div class="text-caption text-grey-7">{{ $tr('курсив — n < {0}', [data ? data.minN : 30]) }}</div>
      </div>
      <bi-heat v-if="matrix.rows.length" :row-labels="matrix.rowLabels" :cols="matrix.cols" :values="matrix.values" scale="susceptibility" show-values clickable :text="cellText" :muted="cellMuted" @select="openCell" />
      <empty-state v-else :title="$tr('Ізолятів за період немає')" icon="biotech" />
    </div>

    <q-dialog v-model="dialog.open">
      <q-card style="min-width: 720px; max-width: 95vw">
        <q-card-section class="row items-center">
          <div class="text-subtitle1 text-weight-bold">{{ dialog.title }}</div>
          <q-space />
          <q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-pt-none">
          <q-table :data="dialog.items" :columns="isolateColumns" dense flat row-key="isolateId" :pagination="{ rowsPerPage: 15 }" :loading="dialog.loading" :no-data-label="$tr('Ізолятів немає')">
            <template v-slot:body-cell-orderNumber="props">
              <q-td :props="props"><router-link :to="{ name: 'lab-culture-card', params: { id: props.row.cultureId } }">{{ props.row.orderNumber }}</router-link></q-td>
            </template>
            <template v-slot:body-cell-interpretation="props">
              <q-td :props="props" class="text-center"><b :class="props.row.interpretation === 'R' ? 'text-negative' : props.row.interpretation === 'S' ? 'text-positive' : 'text-warning'">{{ props.row.interpretation }}</b></q-td>
            </template>
          </q-table>
        </q-card-section>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { todayIso } from '../../../utils/format';
import BiHeat from '../../../components/bi/BiHeat.vue';

const yearAgo = () => { const d = new Date(); d.setFullYear(d.getFullYear() - 1); d.setDate(d.getDate() + 1); return d.toISOString().slice(0, 10); };
const dt = v => (v ? new Date(v).toLocaleDateString('uk-UA') : '—');

export default {
  name: 'AntibiogramPage',
  components: { BiHeat },
  mixins: [apiMixin],
  data () {
    return {
      data: null,
      filters: { from: yearAgo(), to: todayIso(), ward: null, specimen: null, firstIsolate: true },
      dialog: { open: false, title: '', items: [], loading: false },
      isolateColumns: [
        { name: 'at', label: _tr('Дата'), field: 'at', format: dt, align: 'left', sortable: true },
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patient', align: 'left', sortable: true },
        { name: 'ward', label: _tr('Відділення'), field: 'ward', align: 'left', sortable: true },
        { name: 'specimen', label: _tr('Матеріал'), field: 'specimen', align: 'left', sortable: true },
        { name: 'phenotypes', label: _tr('Фенотип'), field: r => (r.phenotypes || []).join(', '), align: 'left' },
        { name: 'interpretation', label: 'S/I/R', field: 'interpretation', align: 'center' }
      ]
    };
  },
  computed: {
    params () { const f = this.filters; return { from: f.from, to: f.to, ward: f.ward, specimen: f.specimen, firstIsolate: f.firstIsolate }; },
    wards () { return (this.data && this.data.filters.wards) || []; },
    specimens () { return (this.data && this.data.filters.specimens) || []; },
    cellMap () { const m = {}; ((this.data && this.data.cells) || []).forEach(c => { m[c.organismCode + '|' + c.antibioticCode] = c; }); return m; },
    matrix () {
      const d = this.data || { organisms: [], antibiotics: [] };
      const rows = d.organisms;
      const abs = d.antibiotics.filter(a => rows.some(o => this.cellMap[o.code + '|' + a.code]));
      return {
        rows,
        abs,
        rowLabels: rows.map(o => `${o.name} (${o.n})`),
        cols: abs.map(a => a.code),
        values: rows.map(o => abs.map(a => { const c = this.cellMap[o.code + '|' + a.code]; return c ? c.sPct : null; }))
      };
    }
  },
  created () { this.load(); },
  methods: {
    cell (i, j) { const o = this.matrix.rows[i]; const a = this.matrix.abs[j]; return o && a ? this.cellMap[o.code + '|' + a.code] : null; },
    cellText (i, j) { const c = this.cell(i, j); return c ? Math.round(c.sPct) : ''; },
    cellMuted (i, j) { const c = this.cell(i, j); return !!(c && c.lowN); },
    async load () {
      const res = await this.callApi(() => this.$api.antibiogram(this.params));
      if (res) this.data = res;
    },
    async openCell ({ row, col }) {
      const o = this.matrix.rows[row]; const a = this.matrix.abs[col]; const c = this.cell(row, col);
      this.dialog = { open: true, title: `${o.name} — ${a.name || a.code}: S ${c.sPct}%, n = ${c.n}`, items: [], loading: true };
      try { this.dialog.items = await this.$api.antibiogramIsolates({ ...this.params, organismCode: o.code, antibioticCode: a.code }) || []; } finally { this.dialog.loading = false; }
    }
  }
};
</script>
