<template>
  <div class="tat-page" data-testid="tatPage">
    <page-header :title="$tr('Аналітика TAT')" icon="fas fa-chart-pie" :subtitle="$tr('Turnaround Time: етапи order → collected → received → resulted → verified → released, медіана / P90, SLA')" :breadcrumbs="[{ label: $tr('Аналітика TAT') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn data-guide-id="tat-export" outline dense color="positive" icon="table_view" :label="$tr('Експорт XLSX')" @click="$openApiFile($api.exportXlsxUrl('tat', { from: filters.from, to: filters.to, profileId: filters.profileId, cito: filters.cito || null }), { download: true })" />
      <q-btn outline dense color="negative" icon="picture_as_pdf" :label="$tr('Експорт PDF')" @click="$openApiFile($api.exportPdfUrl('tat', exportFilters), { download: true })" />
      <q-btn outline dense color="secondary" icon="description" :label="$tr('Експорт CSV')" @click="$openApiFile($api.exportCsvUrl('tat', exportFilters), { download: true })" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input data-guide-id="tat-from" v-model="filters.from" dense outlined type="date" stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input data-guide-id="tat-to" v-model="filters.to" dense outlined type="date" stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select data-guide-id="tat-profile" v-model="filters.profileId" dense outlined clearable :label="$tr('Профіль')" :options="profileOptions" emit-value map-options @input="load" /></div>
      <div class="col-6 col-md-2"><q-toggle data-guide-id="tat-cito" v-model="filters.cito" :label="$tr('Тільки CITO')" color="deep-orange-6" keep-color @input="load" /></div>
      <div class="col-6 col-md-3"><q-select data-guide-id="tat-group" v-model="groupBy" dense outlined :label="$tr('Обсяг за')" :options="[{ value: 'day', label: $tr('днями') }, { value: 'profile', label: $tr('профілями') }, { value: 'analyzer', label: $tr('аналізаторами') }, { value: 'employee', label: $tr('співробітниками') }]" emit-value map-options @input="loadVolume" /></div>
    </div>

    <div v-if="tat" class="row q-col-gutter-sm q-mb-md">
      <div class="col-6 col-md-3"><div data-testid="tatMedian" class="kpi-tile kpi-tile--accent"><div class="kpi-tile__label">{{ $tr('Медіана TAT') }}</div><div class="kpi-tile__value">{{ tat.medianMin | minutes }}</div><div class="kpi-tile__hint">{{ $tr('замовлення → видача') }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="Number(tat.slaViolations) ? 'kpi-tile--warning' : 'kpi-tile--positive'"><div data-guide-id="tat-k-p90" class="kpi-tile__label">P90</div><div class="kpi-tile__value">{{ tat.p90Min | minutes }}</div><div class="kpi-tile__hint">{{ $tr('90-й перцентиль') }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="Number(tat.slaViolations) ? 'kpi-tile--negative' : 'kpi-tile--positive'"><div data-guide-id="tat-k-sla" class="kpi-tile__label">{{ $tr('Порушень SLA') }}</div><div class="kpi-tile__value">{{ tat.slaViolations || 0 }}</div><div class="kpi-tile__hint">{{ $tr('понад строк виконання послуги') }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div data-guide-id="tat-k-orders" class="kpi-tile__label">{{ $tr('Замовлень') }}</div><div class="kpi-tile__value">{{ tat.ordersCount || tat.count || tat.orders || totalVolume }}</div><div class="kpi-tile__hint">{{ $tr('за період') }}</div></div></div>
    </div>

    <div v-if="tat && tat.tiles" class="row q-col-gutter-sm q-mb-md" data-guide-id="tat-tiles" data-testid="tatTiles">
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="tiles.citoInSlaPct !== null && tiles.citoInSlaPct < 90 ? 'kpi-tile--negative' : 'kpi-tile--positive'"><div class="kpi-tile__label">{{ $tr('CITO: медіана / у нормі') }}</div><div class="kpi-tile__value">{{ tiles.citoMedianMin | minutes }}</div><div class="kpi-tile__hint">{{ $tr('у нормі: {0}', [tiles.citoInSlaPct === null ? '—' : tiles.citoInSlaPct + ' %']) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Планові: медіана / у нормі') }}</div><div class="kpi-tile__value">{{ tiles.routineMedianMin | minutes }}</div><div class="kpi-tile__hint">{{ $tr('у нормі: {0}', [tiles.routineInSlaPct === null ? '—' : tiles.routineInSlaPct + ' %']) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile" :class="tiles.rejectPct > 5 ? 'kpi-tile--warning' : ''"><div class="kpi-tile__label">{{ $tr('Відхилені пробірки') }}</div><div class="kpi-tile__value">{{ tiles.rejectedSamples }}</div><div class="kpi-tile__hint">{{ $tr('{0} з {1}', [tiles.rejectPct === null ? '—' : tiles.rejectPct + ' %', tiles.samples]) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Тестів за зміну ({0} год)', [tiles.shiftHours]) }}</div><div class="kpi-tile__value">{{ tiles.testsPerShift }}</div><div class="kpi-tile__hint">{{ $tr('усього за період: {0}', [tiles.testsResulted]) }}</div></div></div>
    </div>

    <div class="row q-col-gutter-md">
      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md">
          <div data-guide-id="tat-waterfall" class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Етапи виконання (медіана, хв)') }}</div>
          <div v-if="stages.length">
            <div v-for="(s, i) in stages" :key="s.name" class="row items-center q-mb-xs">
              <div class="col-4 text-caption" :class="s.overNorm ? 'text-negative text-weight-bold' : 'text-grey-8'" :data-testid="`tatStage-${i}`">{{ stageLabel(s.name) }}<span v-if="s.normMin" class="text-grey-6"> {{ $tr('(норма {0} хв)', [s.normMin]) }}</span></div>
              <div class="col-8 row no-wrap items-center">
                <div :style="{ width: offsetPct(i) + '%' }" />
                <div class="tat-bar" :style="{ width: widthPct(s) + '%', background: stageColor(i) }">{{ s.medianMin | minutes }}</div>
              </div>
            </div>
            <div v-if="tat && tat.analytics && tat.analytics.n" class="row items-center q-mt-sm" data-guide-id="tat-analytics-stage"><div class="col-4 text-caption text-grey-8">{{ $tr('Аналітика (прилад)') }}</div><div class="col-8 text-caption"><b>{{ tat.analytics.medianMin | minutes }}</b> <span class="text-grey-6">{{ $tr('медіана від початку аналітичного процесу до результату, 90-й процентиль {0}, проб: {1}', [_f('minutes')(tat.analytics.p90Min), tat.analytics.n]) }}</span></div></div>
            <div class="row items-center q-mt-sm"><div class="col-4 text-caption text-weight-bold">{{ $tr('Разом') }}</div><div class="col-8 text-caption">{{ totalStages | minutes }} <span class="text-grey-6">{{ $tr('(сума медіан етапів)') }}</span></div></div>
          </div>
          <empty-state v-else :title="$tr('Етапи TAT відсутні')" icon="timer_off" :hint="$tr('Потрібні замовлення з повним циклом за період')" />
        </div>
      </div>

      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md">
          <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Обсяг досліджень ({0})', [groupLabel]) }}</div>
          <svg v-if="volumeRows.length" :viewBox="`0 0 ${vw} ${vh}`" style="width: 100%; height: 220px" data-testid="volumeChart">
            <g v-for="(v, i) in volumeRows" :key="i">
              <rect :x="barX(i)" :y="barY(v)" :width="barW" :height="vh - 24 - barY(v)" fill="#4274A7" rx="2"><title>{{ v.label }}: {{ v.count }}</title></rect>
              <text :x="barX(i) + barW / 2" :y="barY(v) - 3" text-anchor="middle" font-size="9" fill="#374151">{{ v.count }}</text>
              <text v-if="volumeRows.length <= 16 || i % Math.ceil(volumeRows.length / 16) === 0" :x="barX(i) + barW / 2" :y="vh - 10" text-anchor="middle" font-size="8" fill="#6b7280">{{ shortLabel(v.label) }}</text>
            </g>
          </svg>
          <empty-state v-else :title="$tr('Даних про обсяг немає')" icon="bar_chart" />
        </div>
      </div>

      <div class="col-12">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ $tr('За профілями') }}</span><span class="text-caption text-grey-6">{{ $tr('медіана / P90 / порушення SLA') }}</span></div>
          <q-table data-guide-id="tat-by-profile" :data="byProfile" :columns="profileColumns" dense flat row-key="profileId" :pagination="{ rowsPerPage: 25, sortBy: 'p90Min', descending: true }" :no-data-label="$tr('Даних за профілями немає')">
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
            <span>{{ $tr('Відхилення результатів') }}</span>
            <q-btn-toggle v-model="abnGroup" dense no-caps unelevated toggle-color="primary" :options="abnOptions" @input="loadAbnormal" />
          </div>
          <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Усього результатів: {0}, з відхиленням: {1}, критичних: {2}', [abn.total || 0, abn.abnormal || 0, abn.critical || 0]) }}</div>
          <q-table :data="abn.items || []" :columns="abnColumns" dense flat row-key="key" :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('За період відхилень немає')" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { daysAgoIso, todayIso } from '../../utils/format';

const STAGE_LABELS = {
  'order→collected': _tr('Замовлення → забір'), 'collected→received': _tr('Забір → прийом'), 'received→resulted': _tr('Прийом → результат'),
  'resulted→verified': _tr('Результат → верифікація'), 'verified→released': _tr('Верифікація → видача'),
  order: _tr('Замовлення → забір'), collected: _tr('Забір → прийом'), received: _tr('Прийом → результат'), resulted: _tr('Результат → верифікація'), verified: _tr('Верифікація → видача'), released: _tr('Видача')
};
const COLORS = ['#0178BC', '#318F94', '#5EC58C', '#4274A7', '#7c3aed', '#f2c037'];

export default {
  name: 'LabAnalyticsTat',
  mixins: [apiMixin],
  data () {
    return {
      tat: null, volume: [], groupBy: 'day', abn: {}, abnGroup: 'test',
      abnOptions: [{ value: 'test', label: _tr('За показниками') }, { value: 'section', label: _tr('За секціями') }, { value: 'method', label: _tr('За методиками') }, { value: 'day', label: _tr('За днями') }],
      abnColumns: [
        { name: 'key', label: _tr('Ключ'), field: 'key', align: 'left', sortable: true },
        { name: 'total', label: _tr('Результатів'), field: 'total', align: 'right', sortable: true },
        { name: 'abnormal', label: _tr('Відхилень'), field: 'abnormal', align: 'right', sortable: true },
        { name: 'abnormalPct', label: _tr('% відхилень'), field: r => r.abnormalPct + '%', align: 'right', sortable: true },
        { name: 'critical', label: _tr('Критичних'), field: 'critical', align: 'right', sortable: true }
      ],
      filters: { from: daysAgoIso(30), to: todayIso(), profileId: null, cito: false },
      vw: 600, vh: 220,
      profileColumns: [
        { name: 'name', label: _tr('Профіль'), field: r => r.profileName || r.name || r.profileCode, align: 'left', sortable: true },
        { name: 'count', label: _tr('К-сть'), field: r => r.count || r.ordersCount || r.n || 0, align: 'right', sortable: true },
        { name: 'medianMin', label: _tr('Медіана'), field: 'medianMin', align: 'right', sortable: true },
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
      const rows = list.map(v => ({ label: v.label || v.key || v.name || v.day || v.date || v.group || '—', count: Number(v.count || v.total || v.value || v.tests || v.orders) || 0 }));
      return this.groupBy === 'day' ? rows.sort((a, b) => String(a.label).localeCompare(String(b.label))) : rows;
    },
    totalVolume () { return this.volumeRows.reduce((s, v) => s + v.count, 0); },
    maxVolume () { return Math.max(...this.volumeRows.map(v => v.count), 1); },
    barW () { return Math.max(4, (this.vw - 20) / Math.max(this.volumeRows.length, 1) - 4); },
    exportFilters () { return { from: this.filters.from, to: this.filters.to, profileId: this.filters.profileId, cito: this.filters.cito || null }; },
    groupLabel () { return { day: _tr('по днях'), profile: _tr('по профілях'), analyzer: _tr('по аналізаторах'), employee: _tr('по співробітниках') }[this.groupBy]; }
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
