<template>
  <div class="q-pa-md" data-testid="criticalJournalPage">
    <page-header :title="$tr('Журнал критичних значень')" icon="fas fa-exclamation-circle" :breadcrumbs="[{ label: $tr('Журнали') }, { label: $tr('Журнал критичних значень') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
    </page-header>
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input v-model="filter.from" type="date" dense outlined stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filter.to" type="date" dense outlined stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-6 col-md-3"><q-input v-model="filter.testCode" dense outlined clearable debounce="400" :label="$tr('Показник')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-toggle v-model="filter.late" dense :label="$tr('Лише із запізненням')" data-testid="criticalJournalLate" @input="load" /></div>
      <div class="col-12 col-md-3 row justify-end q-gutter-xs">
        <q-btn flat dense color="primary" icon="print" :label="$tr('Друк')" @click="print" />
        <q-btn flat dense color="primary" label="Excel" data-testid="criticalJournalXlsx" @click="exportXlsx" />
      </div>
    </div>
    <div v-if="summary" class="q-mb-sm text-body2" data-testid="criticalJournalSummary">
      {{ $tr('Критичних {0} · повідомлено вчасно {1} ({2} %) · медіана {3} хв · ескалацій {4}', [summary.total, summary.onTime, summary.onTimePercent, summary.medianMinutes == null ? '—' : summary.medianMinutes, summary.escalated]) }}
    </div>
    <div class="medlink-card critical-journal">
      <q-markup-table flat dense separator="cell" data-testid="criticalJournalTable">
        <thead>
          <tr>
            <th class="text-left">{{ $tr('Дата й час результату') }}</th>
            <th class="text-left">{{ $tr('Пацієнт') }}</th>
            <th class="text-left">{{ $tr('Відділення') }}</th>
            <th class="text-left">{{ $tr('Показник') }}</th>
            <th class="text-right">{{ $tr('Значення') }}</th>
            <th class="text-left">{{ $tr('Критична межа') }}</th>
            <th class="text-left">{{ $tr('Верифікував') }}</th>
            <th class="text-left">{{ $tr('Кому повідомлено') }}</th>
            <th class="text-left">{{ $tr('Спосіб') }}</th>
            <th class="text-left">{{ $tr('Час сповіщення') }}</th>
            <th class="text-right">{{ $tr('Хв від результату') }}</th>
            <th class="text-left">Read-back</th>
            <th class="text-left">{{ $tr('Хто повідомив') }}</th>
            <th class="text-left">{{ $tr('Ескалація') }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="r in rows" :key="r.alertId || r.resultId" :class="{ 'text-negative': r.late || !r.notifiedAt }">
            <td>{{ r.resultAt | datetime }}</td>
            <td>{{ r.patientName }}</td>
            <td>{{ r.department }}</td>
            <td>{{ r.testName }}</td>
            <td class="text-right">{{ r.value }} {{ r.unit }}</td>
            <td>{{ r.criticalLimit }}</td>
            <td>{{ r.verifiedBy }}</td>
            <td>{{ r.recipientName }}</td>
            <td>{{ methodLabel(r.method) }}</td>
            <td>{{ r.notifiedAt | datetime }}</td>
            <td class="text-right">{{ r.minutesToNotify }}</td>
            <td>{{ r.method === 'PHONE' ? (r.readback ? $tr('так') : $tr('ні')) : '' }}</td>
            <td>{{ r.notifiedBy }}</td>
            <td>{{ r.escalated ? $tr('так') : '' }}</td>
          </tr>
          <tr v-if="!rows.length"><td colspan="14" class="text-grey-6">{{ $tr('Записів немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import criticalApi from '../../../services/criticalApi';
import { criticalMethodLabel } from '../../../components/critical/criticalMethods';
import { downloadBlob } from '../../../utils/format';
import { http } from '../../../services/http';

function monthStart () {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-01`;
}

export default {
  name: 'CriticalJournalPage',
  data () {
    return { filter: { from: monthStart(), to: null, testCode: null, late: false }, rows: [], summary: null, loading: false };
  },
  created () { this.load(); },
  methods: {
    methodLabel (m) { return m ? criticalMethodLabel(m) : ''; },
    params () { return { from: this.filter.from, to: this.filter.to, testCode: this.filter.testCode, late: this.filter.late || null }; },
    async load () {
      this.loading = true;
      try {
        const res = await criticalApi.journal(this.params());
        this.rows = res.rows || []; this.summary = res.summary || null;
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося завантажити') }); } finally { this.loading = false; }
    },
    print () { window.print(); },
    async exportXlsx () {
      try {
        const res = await http.get('/critical-notifications/journal', { params: { ...this.params(), format: 'xlsx' }, responseType: 'blob' });
        downloadBlob(res.data, 'critical-values.xlsx');
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося вивантажити') }); }
    }
  }
};
</script>
