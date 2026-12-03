<template>
  <div data-testid="kpiPage">
    <page-header :title="$tr('Показники лабораторії')" icon="fas fa-tachometer-alt" :breadcrumbs="[{ label: $tr('Показники лабораторії') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="tab !== 'dynamics'" class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input v-model="filters.from" dense outlined type="date" stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filters.to" dense outlined type="date" stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select v-model="filters.department" dense outlined clearable :label="$tr('Відділення')" :options="departments" @input="load" /></div>
      <div class="col-12 col-md-3"><q-select v-model="filters.customer" dense outlined clearable :label="$tr('Замовник')" :options="customers" @input="load" /></div>
      <div class="col-12 col-md-2"><q-toggle v-model="filters.citoOnly" :label="$tr('Тільки CITO')" color="deep-orange-6" keep-color @input="load" /></div>
    </div>

    <q-tabs v-if="canKpi" v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="q-mb-sm" no-caps>
      <q-tab name="kpi" :label="$tr('Показники')" data-testid="kpiTabKpi" />
      <q-tab name="dynamics" :label="$tr('Динаміка за роками')" data-testid="kpiTabDynamics" data-guide-id="kpi-tab-dynamics" />
      <q-tab v-if="canEconomics" name="economics" :label="$tr('Економіка тесту')" />
    </q-tabs>

    <lab-kpi-dynamics v-if="tab === 'dynamics'" />

    <template v-if="tab === 'kpi' && kpi">
      <div class="row q-col-gutter-sm q-mb-md">
        <div v-for="t in tiles" :key="t.key" class="col-6 col-md-2">
          <div class="kpi-tile" :class="t.cls">
            <div class="kpi-tile__label">{{ t.label }}</div>
            <div class="kpi-tile__value">{{ t.value }}</div>
            <div class="kpi-tile__hint" :class="t.deltaCls">{{ t.delta }}</div>
          </div>
        </div>
      </div>

      <div class="row q-col-gutter-md">
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('TAT за етапами, медіана') }}</div>
            <bi-bars v-if="stageRows.length" :rows="stageRows" />
            <empty-state v-else :title="$tr('Немає даних за період')" icon="timer_off" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('CITO у нормі {0} хв, % за тижнями', [kpi.citoNormMin]) }}</div>
            <bi-trend v-if="kpi.tat.citoTrend.length" :labels="kpi.tat.citoTrend.map(x => x.week)" :series="[{ values: kpi.tat.citoTrend.map(x => x.inNormPct), color: '#0178BC' }]" :target="90" :min="50" :max-value="100" unit="%" />
            <empty-state v-else :title="$tr('Немає даних за період')" icon="show_chart" />
          </div>
        </div>

        <div class="col-12">
          <div class="medlink-card">
            <div class="medlink-card__title"><span>{{ $tr('TAT за відділеннями') }}</span></div>
            <q-table :data="kpi.tat.byDepartment" :columns="deptColumns" dense flat row-key="department" :pagination="{ rowsPerPage: 15, sortBy: 'orders', descending: true }" :no-data-label="$tr('Немає даних за період')" />
          </div>
        </div>

        <div class="col-12 col-lg-7">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Навантаження за годинами') }}</div>
            <bi-heat :row-labels="kpi.load.weekdays" :cols="hours" :values="kpi.load.heatmap" />
          </div>
        </div>
        <div class="col-12 col-lg-5">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Навантаження за аналізаторами, тестів на добу') }}</div>
            <bi-bars v-if="kpi.load.byAnalyzer.length" :rows="kpi.load.byAnalyzer.map(a => ({ label: a.analyzer, value: a.perDay }))" />
            <empty-state v-else :title="$tr('Немає даних за період')" icon="precision_manufacturing" />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Брак проб за відділеннями, %') }}</div>
            <bi-bars v-if="rejectRows.length" :rows="rejectRows" color="#C10015" />
            <empty-state v-else :title="$tr('Брак не зафіксовано')" icon="check_circle" />
            <div class="text-subtitle2 text-weight-bold q-mt-md q-mb-sm">{{ $tr('Причини браку') }}</div>
            <bi-bars :rows="kpi.rejections.reasons.map(r => ({ label: r.reason, value: r.count }))" color="#F2C037" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Повтори за показниками, %') }}</div>
            <bi-bars v-if="rerunRows.length" :rows="rerunRows" color="#7c3aed" />
            <empty-state v-else :title="$tr('Повторів немає')" icon="replay" />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Автоверифікація, % за тижнями') }}</div>
            <bi-trend v-if="kpi.autoVerification.trend.length" :labels="kpi.autoVerification.trend.map(x => x.week)" :series="[{ values: kpi.autoVerification.trend.map(x => x.pct), color: '#21BA45' }]" :min="0" :max-value="100" unit="%" />
            <div class="text-subtitle2 text-weight-bold q-mt-md q-mb-sm">{{ $tr('Причини ручної верифікації') }}</div>
            <bi-bars :rows="kpi.autoVerification.blockReasons.map(r => ({ label: r.reason, value: r.count }))" color="#318F94" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Критичні значення: час до повідомлення') }}</div>
            <div class="row q-col-gutter-sm q-mb-sm text-caption">
              <div class="col-4">{{ $tr('Усього') }}: <b>{{ kpi.critical.count }}</b></div>
              <div class="col-4">{{ $tr('Медіана') }}: <b>{{ fmtMin(kpi.critical.medianMin) }}</b></div>
              <div class="col-4">{{ $tr('До 30 хв') }}: <b>{{ fmtPct(kpi.critical.within30Pct) }}</b></div>
            </div>
            <bi-bars :rows="kpi.critical.histogram.map(h => ({ label: h.bucket, value: h.count }))" color="#C10015" />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Замовлення за відділеннями') }}</div>
            <bi-bars :rows="kpi.orders.byDepartment.slice(0, 12).map(r => ({ label: r.department, value: r.orders }))" clickable @select="r => pick('department', r.label)" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Замовлення за замовниками') }}</div>
            <bi-bars :rows="kpi.orders.byCustomer.slice(0, 12).map(r => ({ label: r.customer, value: r.orders }))" color="#318F94" clickable @select="r => pick('customer', r.label)" />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('ВКЯ: відбраковки, % за тижнями') }}</div>
            <bi-trend v-if="kpi.qc.trend.length" :labels="kpi.qc.trend.map(x => x.week)" :series="[{ values: kpi.qc.trend.map(x => x.rejectionPct), color: '#C10015' }]" :min="0" unit="%" />
            <empty-state v-else :title="$tr('Контролів за період немає')" icon="rule" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card">
            <div class="medlink-card__title"><span>{{ $tr('ВКЯ за аналізаторами') }}</span></div>
            <q-table :data="kpi.qc.byAnalyzer" :columns="qcColumns" dense flat row-key="analyzer" :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Контролів за період немає')" />
          </div>
        </div>
      </div>
    </template>

    <template v-if="tab === 'economics'">
      <div v-if="variance" class="row q-col-gutter-sm q-mb-md">
        <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Списання за нормою, грн') }}</div><div class="kpi-tile__value">{{ money(variance.normativeValue) }}</div></div></div>
        <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Фактичне списання, грн') }}</div><div class="kpi-tile__value">{{ money(variance.actualValue) }}</div></div></div>
        <div class="col-6 col-md-3"><div class="kpi-tile" :class="variance.unaccountedLoss > 0 ? 'kpi-tile--negative' : 'kpi-tile--positive'"><div class="kpi-tile__label">{{ $tr('Невраховані втрати, грн') }}</div><div class="kpi-tile__value">{{ money(variance.unaccountedLoss) }}</div><div class="kpi-tile__hint">{{ fmtPct(variance.lossPct) }}</div></div></div>
        <div class="col-6 col-md-3"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Собівартість виконаних тестів, грн') }}</div><div class="kpi-tile__value">{{ money(cost && cost.totalCost) }}</div></div></div>
      </div>
      <div class="medlink-card q-mb-md">
        <div class="medlink-card__title"><span>{{ $tr('Собівартість тесту') }}</span></div>
        <q-table :data="(cost && cost.rows) || []" :columns="costColumns" dense flat row-key="testCode" :pagination="{ rowsPerPage: 15, sortBy: 'varianceValue', descending: true }" :no-data-label="$tr('Норми витрат не налаштовано')" />
      </div>
      <div class="medlink-card">
        <div class="medlink-card__title"><span>{{ $tr('Факт проти норми за позиціями складу') }}</span></div>
        <q-table :data="(variance && variance.rows) || []" :columns="varianceColumns" dense flat row-key="itemId" :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Норми витрат не налаштовано')" />
      </div>
    </template>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { daysAgoIso, todayIso } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';
import BiBars from '../../../components/bi/BiBars.vue';
import BiTrend from '../../../components/bi/BiTrend.vue';
import BiHeat from '../../../components/bi/BiHeat.vue';
import LabKpiDynamics from './LabKpiDynamics.vue';

const num = v => (v == null ? '—' : String(v).replace('.', ','));
const money = v => (v == null ? '—' : Number(v).toLocaleString('uk-UA', { minimumFractionDigits: 2, maximumFractionDigits: 2 }));

export default {
  name: 'LabKpiPage',
  components: { BiBars, BiTrend, BiHeat, LabKpiDynamics },
  mixins: [apiMixin],
  data () {
    return {
      kpi: null, cost: null, variance: null, tab: 'kpi',
      filters: { from: daysAgoIso(29), to: todayIso(), department: null, customer: null, citoOnly: false },
      hours: Array.from({ length: 24 }, (_, i) => String(i)),
      deptColumns: [
        { name: 'department', label: _tr('Відділення'), field: 'department', align: 'left', sortable: true },
        { name: 'orders', label: _tr('Замовлень'), field: 'orders', align: 'right', sortable: true },
        { name: 'cito', label: 'CITO', field: 'cito', align: 'right', sortable: true },
        { name: 'medianMin', label: _tr('Медіана, хв'), field: 'medianMin', format: num, align: 'right', sortable: true },
        { name: 'p90Min', label: _tr('P90, хв'), field: 'p90Min', format: num, align: 'right', sortable: true },
        { name: 'citoInNormPct', label: _tr('CITO у нормі, %'), field: 'citoInNormPct', format: num, align: 'right', sortable: true }
      ],
      qcColumns: [
        { name: 'analyzer', label: _tr('Аналізатор'), field: 'analyzer', align: 'left', sortable: true },
        { name: 'runs', label: _tr('Постановок'), field: 'runs', align: 'right', sortable: true },
        { name: 'warnings', label: _tr('Попереджень'), field: 'warnings', align: 'right', sortable: true },
        { name: 'rejections', label: _tr('Відбраковок'), field: 'rejections', align: 'right', sortable: true },
        { name: 'lockouts', label: _tr('Блокувань'), field: 'lockouts', align: 'right', sortable: true },
        { name: 'lockoutMedianMin', label: _tr('Простій, хв'), field: 'lockoutMedianMin', format: num, align: 'right', sortable: true }
      ],
      costColumns: [
        { name: 'testCode', label: _tr('Показник'), field: r => r.testName || r.testCode, align: 'left', sortable: true },
        { name: 'patientTests', label: _tr('Тестів'), field: 'patientTests', align: 'right', sortable: true },
        { name: 'rerunPct', label: _tr('Повтори, %'), field: 'rerunPct', format: num, align: 'right', sortable: true },
        { name: 'qcRuns', label: _tr('ВКЯ'), field: 'qcRuns', align: 'right', sortable: true },
        { name: 'materialsPerTest', label: _tr('Реагенти, грн'), field: 'materialsPerTest', format: money, align: 'right', sortable: true },
        { name: 'qcSharePerTest', label: _tr('ВКЯ і калібрування, грн'), field: 'qcSharePerTest', format: money, align: 'right', sortable: true },
        { name: 'costPerTest', label: _tr('Собівартість, грн'), field: 'costPerTest', format: money, align: 'right', sortable: true },
        { name: 'price', label: _tr('Ціна, грн'), field: 'price', format: money, align: 'right', sortable: true },
        { name: 'varianceValue', label: _tr('Перевитрата, грн'), field: 'varianceValue', format: money, align: 'right', sortable: true },
        { name: 'variancePct', label: _tr('Перевитрата, %'), field: 'variancePct', format: num, align: 'right', sortable: true }
      ],
      varianceColumns: [
        { name: 'name', label: _tr('Позиція'), field: 'name', align: 'left', sortable: true },
        { name: 'categoryLabel', label: _tr('Категорія'), field: 'categoryLabel', align: 'left', sortable: true },
        { name: 'normativeQty', label: _tr('Норма'), field: 'normativeQty', format: num, align: 'right', sortable: true },
        { name: 'actualQty', label: _tr('Факт'), field: 'actualQty', format: num, align: 'right', sortable: true },
        { name: 'unit', label: _tr('Од.'), field: 'unit', align: 'left' },
        { name: 'deltaValue', label: _tr('Різниця, грн'), field: 'deltaValue', format: money, align: 'right', sortable: true },
        { name: 'deltaPct', label: _tr('Різниця, %'), field: 'deltaPct', format: num, align: 'right', sortable: true }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canKpi () { return allows(this.rights, 'AnalyticsKpiView'); },
    canEconomics () { return allows(this.rights, 'AnalyticsEconomicsView'); },
    departments () { return (this.kpi && this.kpi.filters.departments) || []; },
    customers () { return (this.kpi && this.kpi.filters.customers) || []; },
    stageRows () { return ((this.kpi && this.kpi.tat.stages) || []).filter(s => s.medianMin != null).map(s => ({ label: s.label, value: s.medianMin, text: num(s.medianMin) + ' ' + _tr('хв'), color: s.normMin && s.medianMin > s.normMin ? '#C10015' : '#0178BC' })); },
    rejectRows () { return ((this.kpi && this.kpi.rejections.byDepartment) || []).filter(r => r.rejected > 0).sort((a, b) => b.pct - a.pct).slice(0, 12).map(r => ({ label: r.department, value: r.pct, text: num(r.pct) + ' %' })); },
    rerunRows () { return ((this.kpi && this.kpi.rejections.reruns.byTest) || []).filter(r => r.reruns > 0).slice(0, 12).map(r => ({ label: r.testCode, value: r.pct, text: num(r.pct) + ' %' })); },
    tiles () {
      const t = (this.kpi && this.kpi.tiles) || {};
      const tile = (key, label, value, prev, fmt, better) => {
        const d = value != null && prev != null ? Math.round((value - prev) * 10) / 10 : null;
        const good = d == null || d === 0 ? null : better === 'up' ? d > 0 : d < 0;
        return { key, label, value: fmt(value), delta: d == null ? '' : `${d > 0 ? '+' : ''}${num(d)} ${_tr('до попереднього')}`, deltaCls: good == null ? '' : good ? 'text-positive' : 'text-negative' };
      };
      const pct = v => (v == null ? '—' : num(v) + ' %');
      const min = v => (v == null ? '—' : num(v) + ' ' + _tr('хв'));
      return [
        { ...tile('cito', _tr('CITO у нормі'), t.citoInNormPct, t.citoInNormPctPrev, pct, 'up'), cls: t.citoInNormPct != null && t.citoInNormPct < 90 ? 'kpi-tile--warning' : 'kpi-tile--positive' },
        tile('citoMedian', _tr('CITO, медіана'), t.citoMedianMin, t.citoMedianMinPrev, min, 'down'),
        tile('auto', _tr('Автоверифікація'), t.autoVerifiedPct, t.autoVerifiedPctPrev, pct, 'up'),
        { ...tile('rejected', _tr('Брак проб'), t.rejectedPct, t.rejectedPctPrev, pct, 'down'), cls: t.rejectedPct > 3 ? 'kpi-tile--warning' : '' },
        tile('critical', _tr('Критичні: до повідомлення'), t.criticalNotifyMedianMin, t.criticalNotifyMedianMinPrev, min, 'down'),
        tile('tests', _tr('Тестів'), t.tests, t.testsPrev, v => (v == null ? '—' : Number(v).toLocaleString('uk-UA')), 'up')
      ];
    }
  },
  created () {
    if (!this.canKpi && this.canEconomics) this.tab = 'economics';
    this.load();
  },
  watch: { tab () { if (this.tab !== 'dynamics') this.load(); } },
  methods: {
    money,
    fmtPct (v) { return v == null ? '—' : num(v) + ' %'; },
    fmtMin (v) { return v == null ? '—' : num(v) + ' ' + _tr('хв'); },
    pick (key, value) { this.filters[key] = value; this.load(); },
    async load () {
      const f = this.filters;
      if (this.tab === 'kpi' && this.canKpi) {
        const res = await this.callApi(() => this.$api.labKpi({ from: f.from, to: f.to, department: f.department, customer: f.customer, citoOnly: f.citoOnly || null }));
        if (res) this.kpi = res;
      } else if (this.tab === 'economics' && this.canEconomics) {
        const [cost, variance] = await Promise.all([
          this.callApi(() => this.$api.stockCostReport({ from: f.from, to: f.to })),
          this.callApi(() => this.$api.stockConsumptionVariance({ from: f.from, to: f.to }))
        ]);
        this.cost = cost || null;
        this.variance = variance || null;
      }
    }
  }
};
</script>
