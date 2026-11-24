<template>
  <div data-testid="partnerQualityTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">Показники якості зовнішніх лабораторій</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-quality-from" v-model="from" dense outlined type="date" label="З" @input="load" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-quality-to" v-model="to" dense outlined type="date" label="По" @input="load" /></div>
      </div>
      <q-table data-guide-id="finance-quality-table" :data="rows" :columns="columns" row-key="performerId" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="Зовнішніх лабораторій немає" data-testid="qualityTable">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right"><q-btn data-guide-id="finance-quality-evaluate" flat dense color="primary" icon="star_rate" label="Оцінка" @click="openEval(props.row)" /></q-td>
        </template>
      </q-table>
    </div>

    <div class="medlink-card">
      <div class="section-title q-pa-sm">Щорічна оцінка постачальників (ISO 15189, 6.8)</div>
      <q-table data-guide-id="finance-eval-table" :data="evaluations" :columns="evalColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" no-data-label="Оцінок ще немає" data-testid="evalTable">
        <template v-slot:body-cell-decision="props"><q-td :props="props"><q-chip dense square :color="({ APPROVED: 'green-2', CONDITIONAL: 'amber-2', NOT_APPROVED: 'red-2' })[props.row.decision]">{{ DECISIONS[props.row.decision] }}</q-chip></q-td></template>
      </q-table>
    </div>

    <q-dialog v-model="evalOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">Оцінка постачальника · {{ ev.performerName }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input data-guide-id="finance-eval-dlg-year" v-model.number="ev.year" dense outlined type="number" label="Рік оцінки *" />
          <div v-for="c in criteria" :key="c.key">
            <div class="text-caption text-grey-8">{{ c.label }}: <b>{{ ev[c.key] }}</b></div>
            <q-slider :data-guide-id="`finance-eval-dlg-${c.key}`" v-model="ev[c.key]" :min="1" :max="5" :step="1" markers snap color="primary" />
          </div>
          <div class="text-caption">Підсумок: <b>{{ total }}</b> — рекомендація: {{ DECISIONS[suggested] }}</div>
          <q-select data-guide-id="finance-eval-dlg-decision" v-model="ev.decision" :options="decisionOptions" emit-value map-options dense outlined label="Рішення" />
          <q-input data-guide-id="finance-eval-dlg-note" v-model="ev.note" dense outlined type="textarea" autogrow :label="ev.decision === 'APPROVED' ? 'Коментар' : 'Обґрунтування *'" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-eval-dlg-save" unelevated color="primary" label="Зберегти оцінку" :disable="ev.decision !== 'APPROVED' && !(ev.note || '').trim()" data-testid="evalSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDate } from '../../../utils/format';

const DECISIONS = { APPROVED: 'Схвалено', CONDITIONAL: 'Умовно', NOT_APPROVED: 'Не схвалено' };
const pct = v => (v === null || v === undefined ? '—' : `${v}%`);
const num = (v, suffix = '') => (v === null || v === undefined ? '—' : `${v}${suffix}`);

export default {
  name: 'PartnerQualityTab',
  mixins: [apiMixin],
  data () {
    const d = new Date(); const iso = x => new Date(x.getTime() - x.getTimezoneOffset() * 60000).toISOString().substring(0, 10);
    return {
      DECISIONS, from: iso(new Date(d.getFullYear(), 0, 1)), to: iso(d), rows: [], evaluations: [], evalOpen: false, ev: {},
      decisionOptions: Object.entries(DECISIONS).map(([value, label]) => ({ value, label })),
      criteria: [{ key: 'tatScore', label: 'Терміни виконання (TAT)' }, { key: 'qualityScore', label: 'Якість: відмови, повторні забори' }, { key: 'serviceScore', label: 'Сервіс і комунікація' }, { key: 'priceScore', label: 'Ціна' }],
      columns: [
        { name: 'performer', label: 'Лабораторія', field: 'performerName', align: 'left' },
        { name: 'items', label: 'Проб', field: 'items', align: 'right' },
        { name: 'tat', label: 'TAT середній / медіана, год', field: r => `${num(r.tatAvgHours)} / ${num(r.tatMedianHours)}`, align: 'right' },
        { name: 'onTime', label: 'Вчасно', field: r => pct(r.onTimePct), align: 'right' },
        { name: 'overdue', label: 'Прострочено (в роботі)', field: 'overdueOpen', align: 'right' },
        { name: 'reject', label: 'Частка відмов', field: r => pct(r.rejectRatePct), align: 'right' },
        { name: 'disc', label: 'Розбіжності в рахунках', field: r => `${r.discrepancyLines} рядків · ${Number(r.discrepancyAmount || 0).toFixed(2)} грн`, align: 'right' },
        { name: 'actions', label: '', align: 'right' }
      ],
      evalColumns: [
        { name: 'year', label: 'Рік', field: 'year', align: 'left', sortable: true },
        { name: 'performer', label: 'Лабораторія', field: 'performerName', align: 'left' },
        { name: 'total', label: 'Підсумок', field: r => Number(r.totalScore).toFixed(2), align: 'right' },
        { name: 'decision', label: 'Рішення', align: 'left' },
        { name: 'next', label: 'Наступний перегляд', field: r => (r.nextReviewAt ? formatDate(r.nextReviewAt) : '—'), align: 'left' },
        { name: 'note', label: 'Коментар', field: r => r.note || '', align: 'left' }
      ]
    };
  },
  computed: {
    total () { return ((this.ev.tatScore + this.ev.qualityScore + this.ev.serviceScore + this.ev.priceScore) / 4).toFixed(2); },
    suggested () { const t = Number(this.total); return t >= 4 ? 'APPROVED' : t >= 3 ? 'CONDITIONAL' : 'NOT_APPROVED'; }
  },
  created () { this.load(); },
  methods: {
    async load () {
      this.loading = true;
      const [q, e] = await Promise.all([
        this.callApi(() => this.$api.performerQuality({ from: this.from, to: this.to }), { loading: false }),
        this.callApi(() => this.$api.performerEvaluations({}), { loading: false, silent: true })
      ]);
      this.rows = this.asList(q); this.evaluations = this.asList(e);
      this.loading = false;
    },
    openEval (row) { this.ev = { performerId: row.performerId, performerName: row.performerName, year: new Date().getFullYear() - (new Date().getMonth() < 3 ? 1 : 0), tatScore: 4, qualityScore: 4, serviceScore: 4, priceScore: 4, decision: 'APPROVED', note: '' }; this.evalOpen = true; },
    async save () {
      const e = this.ev;
      const ok = await this.callApi(() => this.$api.savePerformerEvaluation({ performerId: e.performerId, year: e.year, tatScore: e.tatScore, qualityScore: e.qualityScore, serviceScore: e.serviceScore, priceScore: e.priceScore, decision: e.decision, note: e.note }), { success: 'Оцінку збережено', loading: false });
      if (ok) { this.evalOpen = false; this.load(); }
    }
  }
};
</script>
