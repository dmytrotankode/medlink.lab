<template>
  <div class="portal-trend" data-testid="portalTrend">
    <div class="row items-center q-mb-sm">
      <q-btn flat dense icon="arrow_back" :label="$tr('Назад')" no-caps @click="$router.back()" />
      <q-space />
      <q-select v-model="code" dense outlined :label="$tr('Показник')" :options="testOptions" emit-value map-options style="min-width: 220px" @input="changeTest" />
    </div>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <div class="medlink-card q-pa-md">
      <div class="text-h6 text-weight-bold">{{ testName }} <span class="text-grey-7 text-subtitle2">({{ code }})</span></div>
      <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Динаміка показника в часі; зелений коридор — референтний інтервал для вас.') }}</div>
      <!-- ≥ 3 точок — графік; 2 — текстове порівняння; 1 — без графіка -->
      <q-banner v-if="view.mode === 'COMPARISON'" dense rounded class="bg-blue-1 text-blue-10 q-mb-sm" data-testid="portalTrendComparison">{{ view.comparison }}</q-banner>
      <div v-if="view.mode === 'SINGLE'" class="text-grey-7 q-mb-sm" data-testid="portalTrendSingle">{{ $tr('Є лише один результат — графік з\'явиться після наступного дослідження.') }}</div>
      <trend-chart v-if="view.showChart" :points="points" :unit="unit" />
      <div v-if="view.corridorChanges" class="text-caption text-grey-7">{{ $tr('Межі норми змінювалися між дослідженнями — у таблиці вказано коридор кожного результату.') }}</div>
      <q-markup-table dense flat class="q-mt-md">
        <thead><tr><th data-guide-id="orders-th-date" class="text-left">{{ $tr('Дата') }}</th><th class="text-right">{{ $tr('Значення') }}</th><th class="text-left">{{ $tr('Норма') }}</th><th class="text-center">{{ $tr('Оцінка') }}</th><th class="text-right">{{ $tr('Зміна') }}</th></tr></thead>
        <tbody>
          <tr v-for="(p, i) in sorted" :key="i">
            <td>{{ p.at | datetime }}</td>
            <td class="text-right text-weight-bold">{{ p.value | num }} {{ unit }}</td>
            <td>{{ p.normLow | num }} – {{ p.normHigh | num }}</td>
            <td class="text-center"><flag-marker :flag="p.flag || 'NONE'" show-label /></td>
            <td class="text-right">{{ delta(i) }}</td>
          </tr>
          <tr v-if="!sorted.length && !loaded"><td colspan="5" class="q-pa-md"><q-skeleton type="text" /></td></tr>
          <tr v-else-if="!sorted.length"><td colspan="5" class="text-center text-grey-6 q-pa-md">{{ $tr('Історії результатів ще немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import TrendChart from '../../components/charts/TrendChart.vue';
import { formatPercent } from '../../utils/format';
import { pointFlag } from '../../utils/trendFlag';

export default {
  name: 'PortalTrend',
  mixins: [apiMixin],
  components: { TrendChart },
  props: { patientId: { type: String, required: true }, testCode: { type: String, required: true } },
  data () { return { code: this.testCode, points: [], loaded: false, view: { mode: 'NONE', showChart: false } }; },
  computed: {
    tests () { return this.$store.getters['dictionaries/items']('tests'); },
    testOptions () { return this.tests.map(t => ({ value: t.code, label: `${t.code} — ${t.name}` })); },
    testDef () { return this.tests.find(t => t.code === this.code); },
    testName () { return (this.testDef && this.testDef.name) || (this.points[0] && this.points[0].testName) || this.code; },
    unit () { return (this.points.slice(-1)[0] && this.points.slice(-1)[0].unit) || (this.testDef && this.testDef.unit) || ''; },
    sorted () { return [...this.points].sort((a, b) => new Date(b.at) - new Date(a.at)); }
  },
  created () { this.$store.dispatch('dictionaries/load', 'tests'); this.load(); },
  methods: {
    delta (i) { const cur = this.sorted[i]; const prev = this.sorted[i + 1]; if (!prev || !Number(prev.value)) return '—'; return formatPercent((Number(cur.value) - Number(prev.value)) / Number(prev.value) * 100); },
    async load () {
      const res = await this.callApi(() => this.$api.portalTrendView(this.patientId, this.code));
      this.view = res || { mode: 'NONE', showChart: false };
      // колір точки — за схемою ЛІС (зелений/жовтий/червоний), межі норми — застосовані до кожної точки
      this.loaded = true;
      this.points = res === undefined ? [] : ((res.points || []).map(p => ({ ...p, flag: pointFlag(p) }))).sort((a, b) => new Date(a.at) - new Date(b.at));
    },
    changeTest () { this.$router.replace({ name: 'portal-trend', params: { patientId: this.patientId, testCode: this.code } }); }
  }
};
</script>
