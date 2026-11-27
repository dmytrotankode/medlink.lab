<template>
  <div>
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input v-model="filter.from" type="date" dense outlined stack-label :label="t('Верифіковано з')" data-guide-id="bi-from" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filter.to" type="date" dense outlined stack-label :label="t('По')" data-guide-id="bi-to" @input="load" /></div>
      <div class="col-6 col-md-3"><q-select v-model="filter.payerId" :options="payers" emit-value map-options clearable dense outlined :label="t('Організація / клієнт')" data-guide-id="bi-payer" @input="load" /></div>
      <div class="col-6 col-md-2"><q-select v-model="filter.state" :options="stateOptions" emit-value map-options dense outlined :label="t('Стан')" data-guide-id="bi-state" @input="load" /></div>
      <div class="col-12 col-md-3 row justify-end q-gutter-xs">
        <q-btn flat dense color="primary" icon="refresh" :label="t('Оновити')" :loading="loading" @click="load" />
      </div>
    </div>
    <div class="medlink-card">
      <div class="medlink-card__title">
        <span>{{ t('Готові бланки: {0}, вибрано: {1}', [rows.length, selected.length]) }}</span>
        <span>
          <q-btn dense unelevated color="primary" icon="print" :label="t('Друк одним файлом')" :disable="!selected.length" class="q-mr-xs" data-guide-id="bi-print-pdf" data-testid="biPrintPdf" @click="print('pdf')" />
          <q-btn dense outline color="primary" icon="folder_zip" :label="t('ZIP окремих бланків')" :disable="!selected.length" class="q-mr-xs" data-guide-id="bi-print-zip" @click="print('zip')" />
          <q-btn dense outline color="primary" icon="assignment_turned_in" :label="t('Акт передачі')" :disable="!selected.length" data-guide-id="bi-handover" data-testid="biHandover" @click="handoverOpen = true" />
        </span>
      </div>
      <q-table :data="rows" :columns="columns" row-key="orderId" dense flat selection="multiple" :selected.sync="selected" :pagination="{ rowsPerPage: 50 }" :no-data-label="t('Готових бланків за фільтром немає')" data-guide-id="bi-table">
        <template v-slot:body-cell-state="props">
          <q-td :props="props">
            <q-chip v-if="props.row.printCount" dense square color="green-1" text-color="green-9">{{ t('друк ×{0}', [props.row.printCount]) }}</q-chip>
            <q-chip v-if="props.row.sentCount" dense square color="blue-1" text-color="blue-9">{{ t('відправлено ×{0}', [props.row.sentCount]) }}</q-chip>
            <q-icon v-if="props.row.hasConfidential" name="lock" color="deep-orange"><q-tooltip>{{ t('Є конфіденційні показники') }}</q-tooltip></q-icon>
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card q-mt-sm">
      <div class="medlink-card__title"><span>{{ t('Акти передачі результатів') }}</span></div>
      <q-markup-table flat dense>
        <thead><tr><th class="text-left">{{ t('Номер') }}</th><th class="text-left">{{ t('Дата') }}</th><th class="text-left">{{ t('Одержувач') }}</th><th class="text-right">{{ t('Направлень') }}</th><th class="text-right">{{ t('Аркушів') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="a in acts" :key="a.id"><td>{{ a.number }}</td><td>{{ fmt(a.actDate) }}</td><td>{{ a.recipientName }}</td><td class="text-right">{{ a.ordersCount }}</td><td class="text-right">{{ a.sheets }}</td>
            <td class="text-right"><q-btn flat dense icon="picture_as_pdf" color="primary" @click="actPdf(a)" /></td></tr>
          <tr v-if="!acts.length"><td colspan="6" class="text-grey-6">{{ t('Актів ще немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>
    <q-dialog v-model="handoverOpen">
      <q-card style="min-width: 420px" data-guide-id="bi-handover-dialog">
        <q-card-section class="text-h6">{{ t('Акт передачі результатів') }}</q-card-section>
        <q-card-section>
          <q-input v-model="recipient" dense outlined autofocus :label="t('Одержувач (ПІБ, організація) *')" data-testid="biRecipient" />
          <div class="text-caption text-grey-7 q-mt-sm">{{ t('До акта буде включено {0} направлень; кожне записується в журнал друку як «видано».', [selected.length]) }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="t('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="t('Сформувати')" :disable="!recipient" data-testid="biHandoverCreate" @click="createAct" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { downloadBlob, formatDate, formatDateTime } from '../../../utils/format';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'BatchIssuePanel',
  mixins: [apiMixin],
  data () {
    return {
      filter: { from: null, to: null, payerId: null, state: 'notPrinted' }, rows: [], selected: [], acts: [], payers: [], handoverOpen: false, recipient: '',
      stateOptions: [{ label: t('Не друковані'), value: 'notPrinted' }, { label: t('Не відправлені'), value: 'notSent' }, { label: t('Усі'), value: 'all' }],
      columns: [
        { name: 'orderNumber', label: t('Направлення'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'patientName', label: t('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'releasedAt', label: t('Верифіковано'), field: r => formatDateTime(r.releasedAt), align: 'left' },
        { name: 'doctorName', label: t('Лікар'), field: 'doctorName', align: 'left' },
        { name: 'payerName', label: t('Організація'), field: 'payerName', align: 'left' },
        { name: 'state', label: t('Стан'), field: 'orderId', align: 'left' }
      ]
    };
  },
  created () { this.load(); this.loadActs(); this.loadPayers(); },
  methods: {
    t,
    fmt: formatDate,
    async load () {
      const res = await this.callApi(() => this.$api.batchCandidates(this.filter));
      this.rows = (res && res.items) || []; this.selected = [];
    },
    async loadActs () { try { this.acts = (await this.$api.handoverActs()) || []; } catch (e) { this.acts = []; } },
    async loadPayers () { try { const r = await this.$api.getClients(); this.payers = (r.items || r || []).map(p => ({ label: p.name, value: p.id })); } catch (e) { this.payers = []; } },
    async print (format) {
      const res = await this.callApi(() => this.$api.batchPrint({ orderIds: this.selected.map(r => r.orderId), format, titlePage: true }), { success: t('Бланки сформовано') });
      if (!res) return;
      const skipped = Number(res.headers['x-skipped'] || 0);
      if (skipped) this.$q.notify({ type: 'warning', message: t('Пропущено {0} (конфіденційні показники без права доступу)', [skipped]) });
      downloadBlob(res.data, format === 'zip' ? 'results.zip' : 'results.pdf');
      this.load();
    },
    async createAct () {
      const a = await this.callApi(() => this.$api.createHandoverAct({ orderIds: this.selected.map(r => r.orderId), recipientName: this.recipient }), { success: t('Акт сформовано') });
      if (!a) return;
      this.handoverOpen = false; this.recipient = '';
      downloadBlob(await this.$api.handoverActPdf(a.id), `${a.number}.pdf`);
      this.loadActs(); this.load();
    },
    async actPdf (a) { downloadBlob(await this.$api.handoverActPdf(a.id), `${a.number}.pdf`); }
  }
};
</script>
