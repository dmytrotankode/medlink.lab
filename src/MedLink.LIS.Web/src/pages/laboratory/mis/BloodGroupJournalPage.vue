<template>
  <div data-testid="bloodGroupJournalPage">
    <page-header title="Журнал групи крові і резус" icon="fas fa-tint" subtitle="Контрольний журнал реєстрації групи крові і резус приналежності за період" :breadcrumbs="[{ label: 'Звіти лабораторії', to: { name: 'lab-reports' } }, { label: 'Журнал групи крові і резус' }]" />
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="run" />

    <div class="medlink-card q-pa-sm q-mb-sm row q-gutter-sm items-center">
      <q-input data-guide-id="bgj-from" v-model="from" dense outlined type="date" label="З" stack-label data-testid="bgjFrom" />
      <q-input data-guide-id="bgj-to" v-model="to" dense outlined type="date" label="По" stack-label data-testid="bgjTo" />
      <q-btn data-guide-id="bgj-run" unelevated color="primary" icon="play_arrow" label="Сформувати" :loading="loading" data-testid="bgjRun" @click="run" />
      <q-space />
      <span class="inline-block">
        <q-btn data-guide-id="bgj-csv" flat dense color="primary" icon="grid_on" label="Завантажити CSV" :disable="!ready" data-testid="bgjCsv" @click="download('csv')" />
        <q-tooltip v-if="!ready">Спершу сформуйте журнал</q-tooltip>
      </span>
      <span class="inline-block">
        <q-btn data-guide-id="bgj-print" flat dense color="primary" icon="print" label="Друк (PDF)" :disable="!ready" data-testid="bgjPdf" @click="download('pdf')" />
        <q-tooltip v-if="!ready">Спершу сформуйте журнал</q-tooltip>
      </span>
    </div>

    <div v-if="journal" class="medlink-card q-pa-sm">
      <div class="text-subtitle1 text-weight-bold">{{ journal.title }}</div>
      <div class="text-caption text-grey-7 q-mb-sm">Записів: {{ journal.total }}</div>
      <q-table data-guide-id="bgj-table" :data="journal.rows" :columns="columns" row-key="orderId" dense flat :pagination="{ rowsPerPage: 50 }" no-data-label="За вибраний період записів немає" data-testid="bgjTable">
        <template v-slot:body-cell-orderNumber="props">
          <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }">{{ props.row.orderNumber }}</router-link></q-td>
        </template>
      </q-table>
    </div>
    <empty-state v-else-if="!loading" title="Журнал ще не сформовано" icon="description" hint="Оберіть період і натисніть «Сформувати»" />
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDateTime } from '../../../utils/format';

const iso = d => d.toISOString().slice(0, 10);

export default {
  name: 'BloodGroupJournalPage',
  mixins: [apiMixin],
  data () {
    const now = new Date();
    return { from: iso(new Date(now.getTime() - 30 * 864e5)), to: iso(now), journal: null };
  },
  computed: {
    params () { return { from: this.from, to: this.to }; },
    ready () { return !!this.journal; },
    columns () {
      return [
        { name: 'no', label: '№', field: 'no', align: 'right' },
        { name: 'date', label: 'Дата', field: r => formatDateTime(r.date), align: 'left', sortable: true, sort: (a, b, ra, rb) => new Date(ra.date) - new Date(rb.date) },
        { name: 'patientName', label: 'Пацієнт', field: 'patientName', align: 'left', sortable: true },
        { name: 'orderNumber', label: '№ замовлення', field: 'orderNumber', align: 'left', sortable: true },
        { name: 'bloodGroup', label: 'Група крові', field: r => r.bloodGroup || '—', align: 'left', sortable: true },
        { name: 'rh', label: 'Резус', field: r => r.rh || '—', align: 'left', sortable: true },
        { name: 'performer', label: 'Виконавець', field: r => r.performer || '—', align: 'left' },
        { name: 'device', label: 'Прилад / методика', field: r => r.device || '—', align: 'left' }
      ];
    }
  },
  created () { this.run(); },
  methods: {
    download (format) { if (this.ready) this.$openApiFile(this.$api.bloodGroupJournalUrl(this.params, format)); },
    async run () {
      const j = await this.callApi(() => this.$api.bloodGroupJournal(this.params));
      if (j) this.journal = j;
    }
  }
};
</script>
