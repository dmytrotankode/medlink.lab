<template>
  <div class="tat-page" data-testid="tatPage">
    <page-header title="Аналітика TAT" icon="fas fa-chart-pie" subtitle="Turnaround Time: етапи order → collected → received → resulted → verified → released, медіана / P90, SLA" :breadcrumbs="[{ label: 'Аналітика TAT' }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn data-guide-id="tat-export" outline dense color="positive" icon="table_view" label="Експорт XLSX" @click="$openApiFile($api.exportXlsxUrl('tat', { from: filters.from, to: filters.to, profileId: filters.profileId, cito: filters.cito || null }), { download: true })" />
      <q-btn outline dense color="negative" icon="picture_as_pdf" label="Експорт PDF" @click="$openApiFile($api.exportPdfUrl('tat', exportFilters), { download: true })" />
      <q-btn outline dense color="secondary" icon="description" label="Експорт CSV" @click="$openApiFile($api.exportCsvUrl('tat', exportFilters), { download: true })" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input data-guide-id="tat-from" v-model="filters.from" dense outlined type="date" stack-label label="З" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input data-guide-id="tat-to" v-model="filters.to" dense outlined type="date" stack-label label="По" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select data-guide-id="tat-profile" v-model="filters.profileId" dense outlined clearable label="Профіль" :options="profileOptions" emit-value map-options @input="load" /></div>
      <div class="col-6 col-md-2"><q-toggle data-guide-id="tat-cito" v-model="filters.cito" label="Тільки CITO" color="deep-orange-6" keep-color @input="load" /></div>
      <div class="col-6 col-md-3"><q-select data-guide-id="tat-group" v-model="groupBy" dense outlined label="Обсяг за" :options="[{ value: 'day', label: 'днями' }, { value: 'profile', label: 'профілями' }, { value: 'analyzer', label: 'аналізаторами' }, { value: 'employee', label: 'співробітниками' }]" emit-value map-options @input="loadVolume" /></div>
    </div>

    <div v-if="tat" class="row q-col-gutter-sm q-mb-md">
      <div class="col-6 col-md-3"><div data-testid="tatMedian" class="kpi-tile kpi-tile--accent"><div class="kpi-tile__label">Медіана TAT</div><div class="kpi-tile__value">{{ tat.medianMin | minutes }}</div><div class="kpi-tile__hint">замовлення → видача</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="Number(tat.slaViolations) ? 'kpi-tile--warning' : 'kpi-tile--positive'"><div data-guide-id="tat-k-p90" class="kpi-tile__label">P90</div><div class="kpi-tile__value">{{ tat.p90Min | minutes }}</div><div class="kpi-tile__hint">90-й перцентиль</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="Number(tat.slaViolations) ? 'kpi-tile--negative' : 'kpi-tile--positive'"><div data-guide-id="tat-k-sla" class="kpi-tile__label">Порушень SLA</div><div class="kpi-tile__value">{{ tat.slaViolations || 0 }}</div><div class="kpi-tile__hint">понад turnaroundHours профілю</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div data-guide-id="tat-k-orders" class="kpi-tile__label">Замовлень</div><div class="kpi-tile__value">{{ tat.ordersCount || tat.count || totalVolume }}</div><div class="kpi-tile__hint">за період</div></div></div>
    </div>

    <div v-if="tat && tat.tiles" class="row q-col-gutter-sm q-mb-md" data-guide-id="tat-tiles" data-testid="tatTiles">
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="tiles.citoInSlaPct !== null && tiles.citoInSlaPct < 90 ? 'kpi-tile--negative' : 'kpi-tile--positive'"><div class="kpi-tile__label">CITO: медіана / у нормі</div><div class="kpi-tile__value">{{ tiles.citoMedianMin | minutes }}</div><div class="kpi-tile__hint">у нормі: {{ tiles.citoInSlaPct === null ? '—' : tiles.citoInSlaPct + ' %' }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">Планові: медіана / у нормі</div><div class="kpi-tile__value">{{ tiles.routineMedianMin | minutes }}</div><div class="kpi-tile__hint">у нормі: {{ tiles.routineInSlaPct === null ? '—' : tiles.routineInSlaPct + ' %' }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="tiles.rejectPct > 5 ? 'kpi-tile--warning' : ''"><div class="kpi-tile__label">Відхилені пробірки</div><div class="kpi-tile__value">{{ tiles.rejectedSamples }}</div><div class="kpi-tile__hint">{{ tiles.rejectPct === null ? '—' : tiles.rejectPct + ' %' }} з {{ tiles.samples }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">Тестів за зміну ({{ tiles.shiftHours }} год)</div><div class="kpi-tile__value">{{ tiles.testsPerShift }}</div><div class="kpi-tile__hint">усього за період: {{ tiles.testsResulted }}</div></div></div>
    </div>

    <div class="row q-col-gutter-md">
      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md">
          <div data-guide-id="tat-waterfall" class="text-subtitle2 text-weight-bold q-mb-sm">Waterfall етапів (медіана, хв)</div>
          <div v-if="stages.length">
            <div v-for="(s, i) in stages" :key="s.name" class="row items-center q-mb-xs">
              <div class="col-4 text-caption" :class="s.overNorm ? 'text-negative text-weight-bold' : 'text-grey-8'" :data-testid="`tatStage-${i}`">{{ stageLabel(s.name) }}<span v-if="s.normMin" class="text-grey-6"> (норма {{ s.normMin }} хв)</span></div>
              <div class="col-8 row no-wrap items-center">
                <div :style="{ width: offsetPct(i) + '%' }" />
                <div class="tat-bar" :style="{ width: widthPct(s) + '%', background: stageColor(i) }">{{ s.medianMin | minutes }}</div>
              </div>
            </div>
            <div v-if="tat && tat.analytics && tat.analytics.n" class="row items-center q-mt-sm" data-guide-id="tat-analytics-stage"><div class="col-4 text-caption text-grey-8">Аналітика (прилад)</div><div class="col-8 text-caption"><b>{{ tat.analytics.medianMin | minutes }}</b> <span class="text-grey-6">медіана від початку аналітичного процесу до результату, 90-й процентиль {{ tat.analytics.p90Min | minutes }}, проб: {{ tat.analytics.n }}</span></div></div>
            <div class="row items-center q-mt-sm"><div class="col-4 text-caption text-weight-bold">Разом</div><div class="col-8 text-caption">{{ totalStages | minutes }} <span class="text-grey-6">(сума медіан етапів)</span></div></div>
          </div>
          <empty-state v-else title="Етапи TAT відсутні" icon="timer_off" hint="Потрібні замовлення з повним циклом за період" />
        </div>
      </div>

      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md">
          <div class="text-subtitle2 text-weight-bold q-mb-sm">Обсяг досліджень ({{ groupLabel }})</div>
          <svg v-if="volumeRows.length" :viewBox="`0 0 ${vw} ${vh}`" style="width: 100%; height: 220px" data-testid="volumeChart">
            <g v-for="(v, i) in volumeRows" :key="i">
              <rect :x="barX(i)" :y="barY(v)" :width="barW" :height="vh - 24 - barY(v)" fill="#4274A7" rx="2"><title>{{ v.label }}: {{ v.count }}</title></rect>
              <text :x="barX(i) + barW / 2" :y="barY(v) - 3" text-anchor="middle" font-size="9" fill="#374151">{{ v.count }}</text>
              <text v-if="volumeRows.length <= 16 || i % Math.ceil(volumeRows.length / 16) === 0" :x="barX(i) + barW / 2" :y="vh - 10" text-anchor="middle" font-size="8" fill="#6b7280">{{ shortLabel(v.label) }}</text>
            </g>
          </svg>
          <empty-state v-else title="Даних про обсяг немає" icon="bar_chart" />
        </div>
      </div>

      <div class="col-12">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>За профілями</span><span class="text-caption text-grey-6">медіана / P90 / порушення SLA</span></div>
          <q-table data-guide-id="tat-by-profile" :data="byProfile" :columns="profileColumns" dense flat row-key="profileId" :pagination="{ rowsPerPage: 25, sortBy: 'p90Min', descending: true }" no-data-label="Даних за профілями немає">
            <template v-slot:body-cell-medianMin="props"><q-td :props="props" class="text-right">{{ props.row.medianMin | minutes }}</q-td></template>
            <template v-slot:body-cell-p90Min="props"><q-td :props="props" class="text-right">{{ props.row.p90Min | minutes }}</q-td></template>
            <template v-slot:body-cell-sla="props"><q-td :props="props" class="text-right"><q-badge :color="Number(props.row.slaViolations) ? 'negative' : 'positive'" :label="String(props.row.slaViolations || 0)" /></q-td></template>
            <template v-slot:body-cell-bar="props"><q-td :props="props"><q-linear-progress :value="Math.min(1, Number(props.row.medianMin) / (maxProfileMin || 1))" color="primary" size="8px" rounded /></q-td></template>
          </q-table>
        </div>
      </div>

      <div class="col-12">
        <div class="medlink-card" data-guide-id="abnormal-stats" data-testid="abnormalStats">
          <div class="medlink-card__title">
            <span>Відхилення результатів</span>
            <q-btn-toggle v-model="abnGroup" dense no-caps unelevated toggle-color="primary" :options="abnOptions" @input="loadAbnormal" />
          </div>
          <div class="text-caption text-grey-7 q-mb-sm">Усього результатів: {{ abn.total || 0 }}, з відхиленням: {{ abn.abnormal || 0 }}, критичних: {{ abn.critical || 0 }}</div>
          <q-table :data="abn.items || []" :columns="abnColumns" dense flat row-key="key" :pagination="{ rowsPerPage: 15 }" no-data-label="За період відхилень немає" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { daysAgoIso, todayIso } from '../../utils/format';

const STAGE_LABELS = {
  'order→collected': 'Замовлення → забір', 'collected→received': 'Забір → прийом', 'received→resulted': 'Прийом → результат',
  'resulted→verified': 'Результат → верифікація', 'verified→released': 'Верифікація → видача',
  order: 'Замовлення → забір', collected: 'Забір → прийом', received: 'Прийом → результат', resulted: 'Результат → верифікація', verified: 'Верифікація → видача', released: 'Видача'
};
const COLORS = ['#0178BC', '#318F94', '#5EC58C', '#4274A7', '#7c3aed', '#f2c037'];

export default {
  name: 'LabAnalyticsTat',
  mixins: [apiMixin],
  data () {
    return {
      tat: null, volume: [], groupBy: 'day', abn: {}, abnGroup: 'test',
      abnOptions: [{ value: 'test', label: 'За показниками' }, { value: 'section', label: 'За секціями' }, { value: 'method', label: 'За методиками' }, { value: 'day', label: 'За днями' }],
      abnColumns: [
        { name: 'key', label: 'Ключ', field: 'key', align: 'left', sortable: true },
        { name: 'total', label: 'Результатів', field: 'total', align: 'right', sortable: true },
        { name: 'abnormal', label: 'Відхилень', field: 'abnormal', align: 'right', sortable: true },
        { name: 'abnormalPct', label: '% відхилень', field: r => r.abnormalPct + '%', align: 'right', sortable: true },
        { name: 'critical', label: 'Критичних', field: 'critical', align: 'right', sortable: true }
      ],
      filters: { from: daysAgoIso(30), to: todayIso(), profileId: null, cito: false },
      vw: 600, vh: 220,
      profileColumns: [
        { name: 'name', label: 'Профіль', field: r => r.profileName || r.name || r.profileCode, align: 'left', sortable: true },
        { name: 'count', label: 'К-сть', field: r => r.count || r.ordersCount || 0, align: 'right', sortable: true },
        { name: 'medianMin', label: 'Медіана', field: 'medianMin', align: 'right', sortable: true },
        { name: 'p90Min', label: 'P90', field: 'p90Min', align: 'right', sortable: true },
        { name: 'sla', label: 'SLA', field: 'slaViolations', align: 'right', sortable: true },
        { name: 'bar', label: '', align: 'left', style: 'width: 25%' }
      ]
    };
  },
  computed: {
    profileOptions () { return this.$store.getters['dictionaries/options']('profiles'); },
    tiles () { return (this.tat && this.tat.tiles) || {}; },
    stages () { return (this.tat && this.tat.stages) || []; },
    totalStages () { return this.stages.reduce((s, x) => s + (Number(x.medianMin) || 0), 0); },
    byProfile () { return ((this.tat && this.tat.byProfile) || []).map((r, i) => ({ profileId: r.profileId || i, ...r })); },
    maxProfileMin () { return Math.max(...this.byProfile.map(r => Number(r.medianMin) || 0), 0); },
    volumeRows () {
      const list = Array.isArray(this.volume) ? this.volume : (this.volume && (this.volume.items || this.volume.rows)) || [];
      return list.map(v => ({ label: v.label || v.key || v.name || v.day || v.date || v.group || '—', count: Number(v.count || v.total || v.value) || 0 }));
    },
    totalVolume () { return this.volumeRows.reduce((s, v) => s + v.count, 0); },
    maxVolume () { return Math.max(...this.volumeRows.map(v => v.count), 1); },
    barW () { return Math.max(4, (this.vw - 20) / Math.max(this.volumeRows.length, 1) - 4); },
    exportFilters () { return { from: this.filters.from, to: this.filters.to, profileId: this.filters.profileId, cito: this.filters.cito || null }; },
    groupLabel () { return { day: 'по днях', profile: 'по профілях', analyzer: 'по аналізаторах', employee: 'по співробітниках' }[this.groupBy]; }
  },
  created () { this.$store.dispatch('dictionaries/load', 'profiles'); this.load(); },
  methods: {
    stageLabel (n) { return STAGE_LABELS[n] || n; },
    stageColor (i) { return COLORS[i % COLORS.length]; },
    widthPct (s) { return this.totalStages ? Math.max(4, (Number(s.medianMin) || 0) / this.totalStages * 100) : 0; },
    offsetPct (i) { const before = this.stages.slice(0, i).reduce((s, x) => s + (Number(x.medianMin) || 0), 0); return this.totalStages ? before / this.totalStages * 100 : 0; },
    barX (i) { return 10 + i * ((this.vw - 20) / Math.max(this.volumeRows.length, 1)); },
    barY (v) { return 14 + (1 - v.count / this.maxVolume) * (this.vh - 38); },
    shortLabel (l) { const s = String(l); return s.length > 10 ? (s.match(/^\d{4}-\d{2}-\d{2}/) ? s.slice(5, 10) : s.slice(0, 10) + '…') : s; },
    async load () {
      const res = await this.callApi(() => this.$api.tat({ from: this.filters.from, to: this.filters.to, profileId: this.filters.profileId, cito: this.filters.cito ? true : null }));
      this.tat = res || null;
      this.loadVolume();
      this.loadAbnormal();
    },
    async loadAbnormal () {
      try { this.abn = await this.$api.abnormalStats({ groupBy: this.abnGroup, from: this.filters.from, to: this.filters.to }) || {}; } catch (e) { this.abn = {}; }
    },
    async loadVolume () {
      try { this.volume = await this.$api.volume({ groupBy: this.groupBy, from: this.filters.from, to: this.filters.to }); } catch (e) { this.volume = []; }
    }
  }
};
</script>
