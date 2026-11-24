<template>
  <div data-testid="financeReportsTab">
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input data-guide-id="finance-rep-from" v-model="from" dense outlined type="date" label="З" /></div>
      <div class="col-6 col-md-2"><q-input data-guide-id="finance-rep-to" v-model="to" dense outlined type="date" label="По" /></div>
      <div class="col-12 col-md-3"><q-select data-guide-id="finance-rep-group" v-model="groupBy" :options="groupOptions" emit-value map-options dense outlined label="Виручка за" /></div>
      <div class="col-auto"><q-btn data-guide-id="finance-rep-run" unelevated dense color="primary" icon="refresh" label="Сформувати" :loading="loading" data-testid="reportRun" @click="load" /></div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">Виручка (нараховано) за {{ groupLabel }}</div>
      <q-table data-guide-id="finance-rep-revenue" :data="revenue.rows || []" :columns="revColumns" row-key="key" dense flat :pagination="{ rowsPerPage: 15 }" no-data-label="Немає даних за період" data-testid="revenueTable">
        <template v-slot:bottom-row>
          <q-tr v-if="revenue.totals" class="text-weight-bold"><q-td>Разом</q-td><q-td class="text-right">{{ revenue.totals.orders }}</q-td><q-td />
            <q-td class="text-right">{{ money(revenue.totals.amount) }}</q-td><q-td class="text-right">{{ money(revenue.totals.payerAmount) }}</q-td><q-td class="text-right">{{ money(revenue.totals.patientAmount) }}</q-td></q-tr>
        </template>
      </q-table>
      <div data-guide-id="finance-rep-received" v-if="revenue.received" class="q-pa-sm text-caption text-grey-8">
        Надійшло в касу за період: готівка {{ money(revenue.received.cash) }}, картка {{ money(revenue.received.card) }}, переказ {{ money(revenue.received.transfer) }}; повернення {{ money(revenue.received.refunds) }}; чисто {{ money(revenue.received.net) }} грн.
      </div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">Дебіторка платників на сьогодні</div>
      <q-table data-guide-id="finance-rep-receivables" :data="receivables.rows || []" :columns="rcvColumns" row-key="payerId" dense flat :pagination="{ rowsPerPage: 15 }" no-data-label="Заборгованості платників немає" data-testid="receivablesTable" />
      <div data-guide-id="finance-rep-patient-debt" v-if="receivables.patientDebt" class="q-pa-sm text-caption text-grey-8">
        Борг пацієнтів у касі: {{ receivables.patientDebt.orders }} замовлень на {{ money(receivables.patientDebt.amount) }} грн.
      </div>
    </div>

    <div class="medlink-card">
      <div class="section-title q-pa-sm">Маржа з урахуванням собівартості зовнішніх досліджень</div>
      <q-banner data-guide-id="finance-rep-margin-note" v-if="margin.totals" dense class="bg-blue-grey-1 text-blue-grey-10 q-mx-sm" rounded>
        Вартість реагентів у ЛІС не ведеться й до маржі не входить. Собівартість — за прайсом лабораторій-виконавців.
      </q-banner>
      <div data-guide-id="finance-rep-margin-totals" v-if="margin.totals" class="row q-col-gutter-md q-pa-sm" data-testid="marginTotals">
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Виручка</div><div class="text-h6">{{ money(margin.totals.revenue) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Собівартість send-out</div><div class="text-h6">{{ money(margin.totals.sendOutCost) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Маржа</div><div class="text-h6">{{ money(margin.totals.margin) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Маржа, %</div><div class="text-h6">{{ margin.totals.marginPct }}</div></div>
      </div>
      <q-table data-guide-id="finance-rep-margin-table" :data="margin.byService || []" :columns="marginColumns" row-key="code" dense flat :pagination="{ rowsPerPage: 10 }" no-data-label="Немає даних за період" />
      <q-table data-guide-id="finance-rep-margin-performers" :data="margin.byPerformer || []" :columns="perfColumns" row-key="performerId" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="Зовнішніх досліджень за період немає" />
    </div>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';

const GROUPS = { payer: 'платниками', program: 'програмами', service: 'послугами', point: 'пунктами' };
const money = v => (v === null || v === undefined ? '—' : Number(v).toFixed(2));
const col = (name, label, field, align = 'right') => ({ name, label, field, align });

export default {
  name: 'ReportsTab',
  mixins: [apiMixin],
  data () {
    const d = new Date(); const first = new Date(d.getFullYear(), d.getMonth(), 1);
    const iso = x => new Date(x.getTime() - x.getTimezoneOffset() * 60000).toISOString().substring(0, 10);
    return {
      from: iso(first), to: iso(d), groupBy: 'payer', revenue: {}, receivables: {}, margin: {},
      groupOptions: Object.entries(GROUPS).map(([value, label]) => ({ value, label: label.charAt(0).toUpperCase() + label.slice(1) })),
      revColumns: [
        { name: 'label', label: 'Розріз', field: 'label', align: 'left' },
        col('orders', 'Замовлень', 'orders'), col('lines', 'Позицій', 'lines'),
        col('amount', 'Нараховано, грн', r => money(r.amount)), col('payerAmount', 'Платник, грн', r => money(r.payerAmount)), col('patientAmount', 'Пацієнт, грн', r => money(r.patientAmount))
      ],
      rcvColumns: [
        { name: 'payer', label: 'Платник', field: r => r.payerName, align: 'left' },
        col('invoiced', 'Виставлено, грн', r => money(r.invoiced)), col('paid', 'Сплачено, грн', r => money(r.paid)), col('outstanding', 'Борг, грн', r => money(r.outstanding)),
        col('a1', '0–30 діб', r => money(r.age0_30)), col('a2', '31–60', r => money(r.age31_60)), col('a3', '61–90', r => money(r.age61_90)), col('a4', '90+', r => money(r.age90plus)),
        col('notInvoiced', 'Ще не виставлено, грн', r => money(r.notInvoiced))
      ],
      marginColumns: [
        { name: 'name', label: 'Послуга', field: r => `${r.code} · ${r.name}`, align: 'left' },
        col('revenue', 'Виручка, грн', r => money(r.revenue)), col('cost', 'Собівартість, грн', r => money(r.sendOutCost)), col('margin', 'Маржа, грн', r => money(r.margin))
      ],
      perfColumns: [
        { name: 'performer', label: 'Лабораторія-виконавець', field: 'performerName', align: 'left' },
        col('tests', 'Досліджень', 'tests'), col('cost', 'Собівартість, грн', r => money(r.cost)), col('withoutPrice', 'Без ціни у прайсі', 'withoutPrice')
      ]
    };
  },
  computed: { groupLabel () { return GROUPS[this.groupBy]; } },
  created () { this.load(); },
  methods: {
    money,
    async load () {
      this.loading = true;
      const p = { from: this.from, to: this.to };
      const [rev, rcv, mar] = await Promise.all([
        this.callApi(() => this.$api.financeRevenue({ ...p, groupBy: this.groupBy }), { loading: false }),
        this.callApi(() => this.$api.financeReceivables(), { loading: false, silent: true }),
        this.callApi(() => this.$api.financeMargin(p), { loading: false, silent: true })
      ]);
      this.revenue = rev || {}; this.receivables = rcv || {}; this.margin = mar || {};
      this.loading = false;
    }
  }
};
</script>
