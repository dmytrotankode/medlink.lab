<template>
  <div data-testid="kpiDynamics" data-guide-id="kpi-dynamics">
    <div class="medlink-card q-pa-sm q-mb-md row q-col-gutter-sm items-center">
      <div class="col-12 col-md-6">
        <q-btn-toggle v-model="mode" unelevated no-caps dense toggle-color="primary" color="grey-3" text-color="grey-8" :options="modes" data-testid="kpiCompareMode" data-guide-id="kpi-compare-mode" @input="load" />
      </div>
      <div class="col-6 col-md-3"><q-input v-model="from" dense outlined type="date" stack-label :label="$tr('З')" data-testid="kpiDynFrom" @input="load" /></div>
      <div class="col-6 col-md-3"><q-input v-model="to" dense outlined type="date" stack-label :label="$tr('По')" data-testid="kpiDynTo" @input="load" /></div>
    </div>

    <template v-if="data">
      <div class="row q-col-gutter-sm q-mb-md" data-testid="kpiCompareTiles" data-guide-id="kpi-compare-tiles">
        <div v-for="t in tiles" :key="t.key" class="col-6 col-md-2">
          <div class="kpi-tile" :data-testid="'kpiCompare-' + t.key">
            <div class="kpi-tile__label">{{ t.label }}</div>
            <div class="kpi-tile__value">{{ t.value }}</div>
            <div v-for="b in t.baselines" :key="b.label" class="kpi-tile__hint" :class="b.cls">{{ b.label }}: {{ b.value }} <b v-if="b.delta">{{ b.delta }}</b></div>
          </div>
        </div>
      </div>

      <div class="row q-col-gutter-md">
        <div class="col-12 col-lg-4">
          <div class="medlink-card q-pa-md" data-testid="kpiMonthlyTests" data-guide-id="kpi-monthly-tests">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Досліджень на добу, середнє за місяць') }}</div>
            <bi-trend :labels="monthLabels" :series="monthlySeries('testsPerDay')" :min="0" legend />
          </div>
        </div>
        <div class="col-12 col-lg-4">
          <div class="medlink-card q-pa-md" data-testid="kpiMonthlyCito" data-guide-id="kpi-monthly-cito">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('CITO у нормі {0} хв, % за місяцями', [citoNorm]) }}</div>
            <bi-trend :labels="monthLabels" :series="monthlySeries('citoInNormPct')" :target="90" :min="0" :max-value="100" unit="%" legend />
          </div>
        </div>
        <div class="col-12 col-lg-4">
          <div class="medlink-card q-pa-md" data-testid="kpiMonthlyTat" data-guide-id="kpi-monthly-tat">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Середній час виконання, хв') }}</div>
            <bi-trend :labels="monthLabels" :series="monthlySeries('avgTatMin')" :min="0" legend />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md" data-testid="kpiWeekly" data-guide-id="kpi-weekly">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Досліджень за тижнями, ковзне середнє за 4 тижні') }}</div>
            <bi-columns v-if="data.weekly.length" :labels="weekLabels" :series="[{ name: $tr('Досліджень'), values: data.weekly.map(w => w.tests), color: '#0178BC' }]" :line="{ name: $tr('Ковзне середнє'), values: data.weekly.map(w => w.movingAvg), color: '#F2C037' }" :label-every="weekEvery" legend />
            <empty-state v-else :title="$tr('Немає даних за період')" icon="bar_chart" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md" data-testid="kpiTatHistogram" data-guide-id="kpi-tat-histogram">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Розподіл часу виконання, хв') }}</div>
            <bi-columns v-if="histTotal" :labels="histLabels" :series="histSeries" stacked :markers="histMarkers" :label-every="4" legend />
            <empty-state v-else :title="$tr('Немає даних за період')" icon="timer_off" />
          </div>
        </div>

        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md" data-testid="kpiPareto" data-guide-id="kpi-pareto">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Причини відмов (брак проб), Парето') }}</div>
            <bi-columns v-if="data.pareto.rejects.length" :labels="data.pareto.rejects.map(r => shortLabel(r.label))" :series="[{ values: data.pareto.rejects.map(r => r.count), color: '#C10015' }]" :line="{ name: $tr('Накопичена частка, %'), values: data.pareto.rejects.map(r => r.cumPct), color: '#374151', percent: true }" legend />
            <empty-state v-else :title="$tr('Брак не зафіксовано')" icon="check_circle" />
          </div>
        </div>
        <div class="col-12 col-lg-6">
          <div class="medlink-card q-pa-md" data-testid="kpiParetoReruns" data-guide-id="kpi-pareto-reruns">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Повтори за показниками, Парето') }}</div>
            <bi-columns v-if="data.pareto.reruns.length" :labels="data.pareto.reruns.map(r => r.label)" :series="[{ values: data.pareto.reruns.map(r => r.count), color: '#7c3aed' }]" :line="{ name: $tr('Накопичена частка, %'), values: data.pareto.reruns.map(r => r.cumPct), color: '#374151', percent: true }" legend />
            <empty-state v-else :title="$tr('Повторів немає')" icon="replay" />
          </div>
        </div>

        <div class="col-12 col-lg-5">
          <div class="medlink-card q-pa-md" data-testid="kpiFunnel" data-guide-id="kpi-funnel">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Воронка: замовлення — видача, середній час між етапами') }}</div>
            <bi-funnel :steps="funnelSteps" />
          </div>
        </div>
        <div class="col-12 col-lg-7">
          <div class="medlink-card q-pa-md" data-testid="kpiAntibiogramYears" data-guide-id="kpi-antibiogram-years">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Чутливість ключових збудників за роками, % S') }}</div>
            <table v-if="data.antibiogram.rows.length" class="kpi-ast">
              <thead>
                <tr>
                  <th>{{ $tr('Збудник') }}</th><th>{{ $tr('Антибіотик') }}</th>
                  <th v-for="y in data.antibiogram.years" :key="y.label">{{ y.label }}</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="r in data.antibiogram.rows" :key="r.organismCode + r.antibioticCode">
                  <td class="text-italic">{{ r.organism }}</td>
                  <td>{{ r.antibiotic }}</td>
                  <td v-for="(y, i) in r.byYear" :key="i" class="kpi-ast__cell" :style="astStyle(y.sPct)" :title="'n = ' + y.n">{{ y.sPct == null ? '—' : num(y.sPct) + ' %' }}</td>
                </tr>
              </tbody>
            </table>
            <empty-state v-else :title="$tr('Немає даних за період')" icon="biotech" />
          </div>
        </div>

        <div class="col-12">
          <div class="medlink-card q-pa-md" data-testid="kpiEconomicsYears" data-guide-id="kpi-economics-years">
            <div class="text-subtitle2 text-weight-bold q-mb-sm">{{ $tr('Економіка за групами досліджень, виручка тис. грн') }}</div>
            <bi-columns v-if="data.economics.rows.length" :labels="data.economics.rows.map(r => shortLabel(r.group))" :series="econSeries" legend :height="230" />
            <q-table :data="data.economics.rows" :columns="econColumns" dense flat row-key="group" class="q-mt-sm" :pagination="{ rowsPerPage: 12 }" :no-data-label="$tr('Немає даних за період')" />
          </div>
        </div>
      </div>
    </template>
    <empty-state v-else-if="!loading" :title="$tr('Немає даних за період')" icon="show_chart" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { daysAgoIso, todayIso } from '../../../utils/format';
import BiTrend from '../../../components/bi/BiTrend.vue';
import BiColumns from '../../../components/bi/BiColumns.vue';
import BiFunnel from '../../../components/bi/BiFunnel.vue';

const num = v => (v == null ? '—' : String(v).replace('.', ','));
const COLORS = ['#0178BC', '#318F94', '#9ca3af'];
const money = v => Number(v).toLocaleString('uk-UA', { maximumFractionDigits: 0 });

export default {
  name: 'LabKpiDynamics',
  components: { BiTrend, BiColumns, BiFunnel },
  mixins: [apiMixin],
  data () {
    return {
      data: null, mode: 'year', from: daysAgoIso(89), to: todayIso(),
      modes: [
        { value: 'prev', label: _tr('З попереднім періодом') },
        { value: 'year', label: _tr('З минулим роком') },
        { value: 'years3', label: _tr('За 3 роки') }
      ]
    };
  },
  computed: {
    citoNorm () { return this.data ? this.data.tatHistogram.citoNormMin : 45; },
    monthLabels () { return this.data && this.data.monthly.length ? this.data.monthly[0].points.map(p => p.month) : []; },
    weekLabels () { return this.data.weekly.map(w => w.week.slice(8, 10) + '.' + w.week.slice(5, 7)); },
    weekEvery () { return Math.max(1, Math.ceil(this.data.weekly.length / 14)); },
    histTotal () { return this.data ? this.data.tatHistogram.buckets.reduce((a, b) => a + b.cito + b.routine, 0) : 0; },
    histLabels () { return this.data.tatHistogram.buckets.map(b => String(b.fromMin)); },
    histSeries () {
      const b = this.data.tatHistogram.buckets;
      return [{ name: _tr('Планові'), values: b.map(x => x.routine), color: '#9ec5e6' }, { name: 'CITO', values: b.map(x => x.cito), color: '#0178BC' }];
    },
    histMarkers () {
      const h = this.data.tatHistogram;
      const pos = m => (m == null ? null : m / h.widthMin);
      return [
        { pos: pos(h.citoNormMin), label: _tr('Норма CITO {0} хв', [h.citoNormMin]), color: '#21BA45' },
        { pos: pos(h.p90Cito), label: _tr('P90 CITO {0} хв', [num(h.p90Cito)]), color: '#C10015' },
        { pos: pos(h.p90Routine), label: _tr('P90 планових {0} хв', [num(h.p90Routine)]), color: '#7c3aed' }
      ].filter(m => m.pos != null);
    },
    funnelSteps () {
      const labels = { ORDERED: _tr('Замовлення'), COLLECTED: _tr('Забір'), RECEIVED: _tr('Прийом у лабораторії'), RESULTED: _tr('Результат'), RELEASED: _tr('Видача') };
      return this.data.funnel.map(s => ({
        label: labels[s.step] || s.step, value: Number(s.count).toLocaleString('uk-UA'), pct: s.pctOfOrders || 0, pctText: s.pctOfOrders == null ? '' : num(s.pctOfOrders) + ' %',
        gapText: s.avgMinFromPrevious == null ? '' : _tr('середній час {0} хв', [num(s.avgMinFromPrevious)])
      }));
    },
    econSeries () {
      return this.data.economics.windows.map((w, i) => ({ name: w.label, values: this.data.economics.rows.map(r => Math.round(r.byWindow[i].revenue / 100) / 10), color: COLORS[i] || '#9ca3af' }));
    },
    econColumns () {
      const w = this.data.economics.windows;
      const cols = [
        { name: 'group', label: _tr('Група'), field: 'group', align: 'left', sortable: true },
        { name: 'tests', label: _tr('Тестів'), field: r => r.byWindow[0].tests, align: 'right', sortable: true, format: v => Number(v).toLocaleString('uk-UA') },
        { name: 'revenue', label: _tr('Виручка, грн'), field: r => r.byWindow[0].revenue, align: 'right', sortable: true, format: money },
        { name: 'avgPrice', label: _tr('Середня ціна, грн'), field: r => r.byWindow[0].avgPrice, align: 'right', format: num }
      ];
      w.slice(1).forEach((x, i) => cols.push({ name: 'b' + i, label: x.label + ', ' + _tr('грн'), field: r => r.byWindow[i + 1].revenue, align: 'right', format: money }));
      if (w.length > 1) cols.push({ name: 'delta', label: _tr('Зміна, %'), field: 'revenueDeltaPct', align: 'right', sortable: true, format: v => (v == null ? '—' : (v > 0 ? '+' : '') + num(v)) });
      return cols;
    },
    tiles () {
      const t = this.data.tiles;
      const cur = t[0];
      const defs = [
        ['tests', _tr('Тестів'), 'tests', v => (v == null ? '—' : Number(v).toLocaleString('uk-UA')), 'up', true],
        ['orders', _tr('Замовлень'), 'orders', v => (v == null ? '—' : Number(v).toLocaleString('uk-UA')), 'up', true],
        ['cito', _tr('CITO у нормі'), 'citoInNormPct', v => (v == null ? '—' : num(v) + ' %'), 'up', false],
        ['tat', _tr('Середній час, хв'), 'avgTatMin', v => (v == null ? '—' : num(v)), 'down', true],
        ['citoTat', _tr('CITO, середній час, хв'), 'citoAvgTatMin', v => (v == null ? '—' : num(v)), 'down', true],
        ['reject', _tr('Брак проб'), 'rejectedPct', v => (v == null ? '—' : num(v) + ' %'), 'down', false]
      ];
      return defs.map(([key, label, field, fmt, better, relative]) => ({
        key, label, value: fmt(cur[field]),
        baselines: t.slice(1).map(b => {
          const a = cur[field]; const p = b[field];
          let delta = '';
          let good = null;
          if (a != null && p != null && p !== 0) {
            const d = relative ? Math.round((a / p - 1) * 1000) / 10 : Math.round((a - p) * 10) / 10;
            delta = (d > 0 ? '+' : '') + num(d) + (relative ? ' %' : ' ' + _tr('п. п.'));
            good = d === 0 ? null : better === 'up' ? d > 0 : d < 0;
          }
          return { label: b.label, value: fmt(p), delta, cls: good == null ? '' : good ? 'text-positive' : 'text-negative' };
        })
      }));
    }
  },
  created () { this.load(); },
  methods: {
    num,
    shortLabel (s) { return s.length > 14 ? s.slice(0, 13) + '…' : s; },
    monthlySeries (field) {
      return this.data.monthly.map((s, i) => ({ name: s.label, values: s.points.map(p => p[field]), color: COLORS[i], dash: i === 2 ? '4 3' : null, width: i === 0 ? 2.5 : 1.8 }));
    },
    astStyle (v) {
      if (v == null) return {};
      return { background: v >= 80 ? '#e6f6ea' : v >= 50 ? '#fff6dd' : '#fde8ea' };
    },
    async load () {
      const res = await this.callApi(() => this.$api.labKpiTrends({ mode: this.mode, from: this.from, to: this.to }));
      if (res) this.data = res;
    }
  }
};
</script>

<style scoped>
.kpi-ast { width: 100%; border-collapse: collapse; font-size: 12px; }
.kpi-ast th { text-align: left; padding: 4px 8px; color: #6b7280; font-weight: 600; border-bottom: 1px solid #e5e7eb; }
.kpi-ast td { padding: 4px 8px; border-bottom: 1px solid #f1f5f9; }
.kpi-ast__cell { text-align: center; font-weight: 600; }
</style>
