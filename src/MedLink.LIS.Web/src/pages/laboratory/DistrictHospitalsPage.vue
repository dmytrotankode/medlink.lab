<template>
  <!-- Клініки-замовники (районні лікарні, комерційні клініки, інші заклади): обсяги, термінові, доставка, брак проб, сума за період; акт виконаних робіт PDF/XLSX -->
  <div data-testid="districtHospitalsPage">
    <page-header :title="$tr('Клініки-замовники')" icon="fas fa-clinic-medical" :breadcrumbs="[{ label: $tr('Клініки-замовники') }]">
      <q-input v-model="from" type="date" dense outlined stack-label :label="$tr('З')" class="q-mr-sm" style="width: 150px" @change="load" />
      <q-input v-model="to" type="date" dense outlined stack-label :label="$tr('По')" class="q-mr-sm" style="width: 150px" @change="load" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>

    <div class="row q-gutter-sm q-mb-sm" v-if="data.totals">
      <q-chip square color="grey-2" text-color="grey-9">{{ $tr('Замовлень:') }} <b class="q-ml-xs">{{ num(data.totals.orders) }}</b></q-chip>
      <q-chip square color="grey-2" text-color="grey-9">{{ $tr('Досліджень:') }} <b class="q-ml-xs">{{ num(data.totals.tests) }}</b></q-chip>
      <q-chip square color="grey-2" text-color="grey-9">{{ $tr('Брак проб:') }} <b class="q-ml-xs">{{ num(data.totals.rejected) }}</b></q-chip>
      <q-chip square color="grey-2" text-color="grey-9">{{ $tr('Сума:') }} <b class="q-ml-xs">{{ money(data.totals.amount) }}</b></q-chip>
      <q-chip v-for="t in data.byType || []" :key="t.type" square color="blue-1" text-color="grey-9" :data-testid="'clinicType-' + t.type">{{ t.name }}: <b class="q-ml-xs">{{ num(t.orders) }}</b><span class="q-ml-xs">· {{ pct(t.sharePct) }} · {{ money(t.amount) }}</span></q-chip>
    </div>

    <q-table :data="data.items || []" :columns="columns" row-key="payerId" dense flat bordered :pagination="{ rowsPerPage: 0 }" hide-pagination
             :no-data-label="$tr('Клінік-замовників немає')" :loading="loading" data-testid="districtTable">
      <template v-slot:body-cell-name="props">
        <q-td :props="props">
          <div class="text-weight-medium">{{ props.row.name }}</div>
          <div class="text-caption text-grey-7" v-if="props.row.contractNumber">{{ $tr('Договір {0}', [props.row.contractNumber]) }}</div>
        </q-td>
      </template>
      <template v-slot:body-cell-rejected="props">
        <q-td :props="props">
          <span :class="props.row.rejectedPct >= 3 ? 'text-negative text-weight-bold' : ''">{{ props.row.rejected }} ({{ pct(props.row.rejectedPct) }})</span>
          <div class="text-caption text-grey-7 ellipsis" style="max-width: 220px" v-if="props.row.topRejectReason" :title="props.row.topRejectReason">{{ props.row.topRejectReason }}</div>
        </q-td>
      </template>
      <template v-slot:body-cell-actions="props">
        <q-td :props="props" class="text-right no-wrap">
          <q-btn flat dense color="primary" icon="description" :label="$tr('Акт')" @click="openAct(props.row)" />
          <q-btn flat dense round icon="picture_as_pdf" :title="$tr('Акт PDF')" @click="downloadAct(props.row, 'pdf')" />
          <q-btn flat dense round icon="grid_on" :title="$tr('Акт XLSX')" @click="downloadAct(props.row, 'xlsx')" />
        </q-td>
      </template>
    </q-table>

    <q-dialog v-model="act.open">
      <q-card style="min-width: 640px; max-width: 94vw">
        <q-card-section>
          <div class="text-h6">{{ act.table && act.table.title }}</div>
          <div class="text-caption text-grey-7" v-if="act.table && act.table.note" style="white-space: pre-line">{{ act.table.note }}</div>
        </q-card-section>
        <q-card-section class="q-pt-none" v-if="act.table">
          <q-markup-table dense flat bordered>
            <thead><tr><th v-for="c in act.table.columns" :key="c.key" :class="c.numeric ? 'text-right' : 'text-left'">{{ c.label }}</th></tr></thead>
            <tbody>
              <tr v-for="(r, i) in act.table.rows" :key="i"><td v-for="c in act.table.columns" :key="c.key" :class="c.numeric ? 'text-right' : 'text-left'">{{ cell(r[c.key], c) }}</td></tr>
              <tr v-if="!act.table.rows.length"><td :colspan="act.table.columns.length" class="text-grey-7">{{ $tr('За період виконаних робіт немає') }}</td></tr>
              <tr v-if="act.table.totalRow" class="text-weight-bold"><td v-for="c in act.table.columns" :key="c.key" :class="c.numeric ? 'text-right' : 'text-left'">{{ cell(act.table.totalRow[c.key], c) }}</td></tr>
            </tbody>
          </q-markup-table>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat icon="picture_as_pdf" :label="'PDF'" @click="downloadAct(act.row, 'pdf')" />
          <q-btn flat icon="grid_on" :label="'XLSX'" @click="downloadAct(act.row, 'xlsx')" />
          <q-btn flat :label="$tr('Закрити')" v-close-popup />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { daysAgoIso, todayIso, formatNumber, formatMoney, formatMinutes, downloadBlob } from '../../utils/format';

export default {
  name: 'DistrictHospitalsPage',
  mixins: [apiMixin],
  data () {
    return {
      from: daysAgoIso(30),
      to: todayIso(),
      data: {},
      act: { open: false, row: null, table: null },
      columns: [
        { name: 'name', label: _tr('Замовник'), field: 'name', align: 'left', sortable: true },
        { name: 'clinicType', label: _tr('Тип'), field: 'clinicTypeName', align: 'left', sortable: true },
        { name: 'orders', label: _tr('Замовлень'), field: 'orders', align: 'right', sortable: true, format: v => formatNumber(v) },
        { name: 'share', label: _tr('Частка замовлень'), field: 'sharePct', align: 'right', sortable: true, format: v => `${formatNumber(v, 1)}%` },
        { name: 'cito', label: _tr('CITO'), field: 'cito', align: 'right', sortable: true },
        { name: 'tests', label: _tr('Досліджень'), field: 'tests', align: 'right', sortable: true, format: v => formatNumber(v) },
        { name: 'delivery', label: _tr('Доставка, медіана'), field: 'deliveryMedianMinutes', align: 'right', sortable: true, format: v => (v === null || v === undefined ? '—' : formatMinutes(v)) },
        { name: 'tat', label: _tr('Від забору до результату'), field: 'turnaroundMedianMinutes', align: 'right', sortable: true, format: v => (v === null || v === undefined ? '—' : formatMinutes(v)) },
        { name: 'rejected', label: _tr('Брак проб'), field: 'rejectedPct', align: 'left', sortable: true },
        { name: 'temperatureViolations', label: _tr('Порушення температури'), field: 'temperatureViolations', align: 'right', sortable: true },
        { name: 'amount', label: _tr('Сума'), field: 'amount', align: 'right', sortable: true, format: v => formatMoney(v) },
        { name: 'actions', label: '', field: 'payerId', align: 'right' }
      ]
    };
  },
  created () { this.load(); },
  methods: {
    num (v) { return formatNumber(v); },
    money (v) { return formatMoney(v); },
    pct (v) { return `${formatNumber(v, 1)}%`; },
    period () { return { from: this.from, to: this.to }; },
    cell (v, c) {
      if (v === null || v === undefined) return '';
      if (c.key === 'price' || c.key === 'sum') return formatMoney(v);
      return c.numeric ? formatNumber(v) : v;
    },
    async load () {
      const res = await this.callApi(() => this.$api.districtSummary(this.period()), { silent: true });
      if (res) this.data = res;
    },
    async openAct (row) {
      const table = await this.callApi(() => this.$api.districtAct(row.payerId, this.period()));
      if (table) this.act = { open: true, row, table };
    },
    async downloadAct (row, format) {
      const blob = await this.callApi(() => this.$api.districtActFile(row.payerId, this.period(), format));
      if (blob) downloadBlob(blob, `akt-${row.code || row.payerId}-${this.from}-${this.to}.${format}`);
    }
  }
};
</script>
