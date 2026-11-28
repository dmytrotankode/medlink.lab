<template>
  <div data-testid="pathologyAnalyticsPage">
    <page-header :title="$tr('Аналітика якості ПГД')" icon="fas fa-chart-line" :breadcrumbs="[{ label: $tr('Патоморфологія') }, { label: $tr('Аналітика якості') }]">
      <q-input data-guide-id="pathanalytics-from" v-model="from" dense outlined type="date" :label="$tr('З')" style="width: 150px" class="q-mr-sm" data-testid="pathAnalyticsFrom" />
      <q-input data-guide-id="pathanalytics-to" v-model="to" dense outlined type="date" :label="$tr('По')" style="width: 150px" class="q-mr-sm" data-testid="pathAnalyticsTo" />
      <q-select data-guide-id="pathanalytics-kind" v-model="kind" dense outlined clearable emit-value map-options :options="kindOptions" :label="$tr('Тип матеріалу')" style="width: 240px" class="q-mr-sm" data-testid="pathAnalyticsKind" />
      <q-btn data-guide-id="pathanalytics-refresh" unelevated color="primary" icon="refresh" :label="$tr('Показати')" :loading="loading" data-testid="pathAnalyticsRefresh" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />

    <template v-if="a">
      <div data-guide-id="pathanalytics-totals" class="row q-col-gutter-sm q-mb-md" data-testid="pathAnalyticsTotals">
        <div v-for="t in totalCards" :key="t.label" class="col-6 col-md-2"><div class="medlink-card q-pa-sm text-center"><div class="text-h5">{{ t.value }}</div><div class="text-caption text-grey-7">{{ t.label }}</div></div></div>
      </div>

      <div class="medlink-card q-pa-sm q-mb-md">
        <div class="text-weight-bold q-mb-xs">{{ $tr('Терміни виконання, год (медіана / P90)') }}</div>
        <q-markup-table data-guide-id="pathanalytics-tat" dense flat bordered data-testid="pathAnalyticsTat">
          <thead><tr><th class="text-left">{{ $tr('Тип матеріалу') }}</th><th>{{ $tr('Справ') }}</th><th>{{ $tr('Надходження → вирізка') }}</th><th>{{ $tr('Вирізка → скельця') }}</th><th>{{ $tr('Скельця → висновок') }}</th><th>{{ $tr('Висновок → видача') }}</th><th>{{ $tr('Усього до висновку') }}</th></tr></thead>
          <tbody>
            <tr v-for="t in a.tat" :key="t.kind">
              <td>{{ t.kindLabel }}</td><td class="text-center">{{ t.cases }}</td>
              <td class="text-center">{{ seg(t.receiptToGross) }}</td><td class="text-center">{{ seg(t.grossToSlides) }}</td><td class="text-center">{{ seg(t.slidesToConclusion) }}</td><td class="text-center">{{ seg(t.conclusionToIssue) }}</td><td class="text-center"><b>{{ seg(t.receiptToConclusion) }}</b></td>
            </tr>
            <tr v-if="!a.tat.length"><td colspan="7" class="text-grey-6">{{ $tr('За обраний період справ немає') }}</td></tr>
          </tbody>
        </q-markup-table>
        <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('«Видача» — перша розсилка підписаного висновку. У дужках — кількість справ, за якими відрізок вимірюється.') }}</div>
      </div>

      <div data-guide-id="pathanalytics-quality" class="row q-col-gutter-md q-mb-md" data-testid="pathAnalyticsQuality">
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Відмови в прийомі') }}</div>
          <div>{{ $tr('{0} із {1} ({2}%)', [q.rejected.count, q.rejected.decided, q.rejected.sharePercent]) }}</div>
          <div v-for="r in q.rejected.byReason" :key="r.reason" class="text-caption">{{ r.reason }}: {{ r.count }} ({{ r.sharePercent }}%)</div>
        </div></div>
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Розбіжність терміновий / плановий') }}</div>
          <div>{{ $tr('Підписаних термінових справ: {0}, оцінено: {1}', [q.citoDiscrepancy.cases, q.citoDiscrepancy.marked]) }}</div>
          <div class="text-caption">{{ $tr('Незначна: {0} · значна: {1} · частка від оцінених: {2}%', [q.citoDiscrepancy.minor, q.citoDiscrepancy.major, q.citoDiscrepancy.sharePercent]) }}</div>
        </div></div>
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Доповнення') }}</div>
          <div>{{ $tr('Доповнень: {0}, змінили діагноз: {1} ({2}%)', [q.addenda.addenda, q.addenda.changedDiagnosis, q.addenda.changedDiagnosisSharePercent]) }}</div>
        </div></div>
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Повторні зрізи та контроль ІГХ') }}</div>
          <div>{{ $tr('Повторних скелець: {0} із {1} ({2}%)', [q.recuts.recut, q.recuts.slides, q.recuts.sharePercent]) }}</div>
          <div class="text-caption">{{ $tr('Контрольних скелець ІГХ: {0}, не пройшли: {1} ({2}%)', [q.ihcControl.controls, q.ihcControl.failed, q.ihcControl.failSharePercent]) }}</div>
        </div></div>
      </div>

      <div data-guide-id="pathanalytics-workload" class="row q-col-gutter-md" data-testid="pathAnalyticsWorkload">
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Навантаження: лікарі-патологи') }}</div>
          <q-markup-table dense flat bordered><thead><tr><th class="text-left">{{ $tr('Лікар') }}</th><th>{{ $tr('Справи') }}</th><th>{{ $tr('Блоки') }}</th><th>{{ $tr('Скельця') }}</th><th>{{ $tr('Підписано') }}</th></tr></thead>
            <tbody><tr v-for="p in a.workload.pathologists" :key="p.id"><td>{{ p.name }}</td><td class="text-center">{{ p.cases }}</td><td class="text-center">{{ p.blocks }}</td><td class="text-center">{{ p.slides }}</td><td class="text-center">{{ p.signed }}</td></tr>
              <tr v-if="!a.workload.pathologists.length"><td colspan="5" class="text-grey-6">{{ $tr('Немає даних') }}</td></tr></tbody></q-markup-table>
        </div></div>
        <div class="col-12 col-md-6"><div class="medlink-card q-pa-sm">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Навантаження: лаборанти') }}</div>
          <q-markup-table dense flat bordered><thead><tr><th class="text-left">{{ $tr('Лаборант') }}</th><th>{{ $tr('Справи') }}</th><th>{{ $tr('Блоки') }}</th><th>{{ $tr('Скельця') }}</th><th>{{ $tr('Операцій') }}</th></tr></thead>
            <tbody><tr v-for="p in a.workload.technicians" :key="p.id"><td>{{ p.name }}</td><td class="text-center">{{ p.cases }}</td><td class="text-center">{{ p.blocks }}</td><td class="text-center">{{ p.slides }}</td><td class="text-center">{{ p.operations }}</td></tr>
              <tr v-if="!a.workload.technicians.length"><td colspan="5" class="text-grey-6">{{ $tr('Немає даних') }}</td></tr></tbody></q-markup-table>
        </div></div>
      </div>
    </template>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';

const KINDS = [['OPERATIVE', _tr('Операційний матеріал')], ['BIOPSY', _tr('Біопсія діагностична')], ['CITO', _tr('Термінова інтраопераційна (CITO)')], ['CONSULT', _tr('Консультація готових препаратів')], ['CYTO', _tr('Цитологічне дослідження')]];
const day = d => d.toISOString().slice(0, 10);

export default {
  name: 'PathologyAnalyticsPage',
  mixins: [apiMixin],
  data () {
    const now = new Date();
    return { a: null, loading: false, from: day(new Date(now.getTime() - 90 * 86400000)), to: day(now), kind: null, kindOptions: KINDS.map(([value, label]) => ({ label, value })) };
  },
  computed: {
    q () { return this.a.quality; },
    totalCards () {
      const t = this.a.totals;
      return [{ label: _tr('Направлень'), value: t.referrals }, { label: _tr('Прийнято'), value: t.accepted }, { label: _tr('Підписано'), value: t.signed }, { label: _tr('Блоків'), value: t.blocks }, { label: _tr('Скелець'), value: t.slides }];
    }
  },
  created () { this.load(); },
  methods: {
    seg (s) {
      if (!s || !s.count) return '—';
      const f = v => String(v).replace('.', ',');
      return `${f(s.medianHours)} / ${f(s.p90Hours)} (${s.count})`;
    },
    async load () {
      this.loading = true;
      try { const r = await this.callApi(() => this.$api.pathAnalytics({ from: this.from, to: this.to, kind: this.kind })); if (r) this.a = r; } finally { this.loading = false; }
    }
  }
};
</script>
