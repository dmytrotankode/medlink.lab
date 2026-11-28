<template>
  <div data-testid="financeReportsTab">
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-6 col-md-2"><q-input data-guide-id="finance-rep-from" v-model="from" dense outlined type="date" :label="$tr('З')" /></div>
      <div class="col-6 col-md-2"><q-input data-guide-id="finance-rep-to" v-model="to" dense outlined type="date" :label="$tr('По')" /></div>
      <div class="col-12 col-md-3"><q-select data-guide-id="finance-rep-group" v-model="groupBy" :options="groupOptions" emit-value map-options dense outlined :label="$tr('Виручка за')" /></div>
      <div class="col-auto"><q-btn data-guide-id="finance-rep-run" unelevated dense color="primary" icon="refresh" :label="$tr('Сформувати')" :loading="loading" data-testid="reportRun" @click="load" /></div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">{{ $tr('Виручка (нараховано) за {0}', [groupLabel]) }}</div>
      <q-table data-guide-id="finance-rep-revenue" :data="revenue.rows || []" :columns="revColumns" row-key="key" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Немає даних за період')" data-testid="revenueTable">
        <template v-slot:bottom-row>
          <q-tr v-if="revenue.totals" class="text-weight-bold"><q-td>{{ $tr('Разом') }}</q-td><q-td class="text-right">{{ revenue.totals.orders }}</q-td><q-td />
            <q-td class="text-right">{{ money(revenue.totals.amount) }}</q-td><q-td class="text-right">{{ money(revenue.totals.payerAmount) }}</q-td><q-td class="text-right">{{ money(revenue.totals.patientAmount) }}</q-td></q-tr>
        </template>
      </q-table>
      <div data-guide-id="finance-rep-received" v-if="revenue.received" class="q-pa-sm text-caption text-grey-8">
        {{ $tr('Надійшло в касу за період: готівка {0}, картка {1}, переказ {2}; повернення {3}; чисто {4} грн.', [money(revenue.received.cash), money(revenue.received.card), money(revenue.received.transfer), money(revenue.received.refunds), money(revenue.received.net)]) }}
      </div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">{{ $tr('Дебіторка платників на сьогодні') }}</div>
      <q-table data-guide-id="finance-rep-receivables" :data="receivables.rows || []" :columns="rcvColumns" row-key="payerId" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Заборгованості платників немає')" data-testid="receivablesTable" />
      <div data-guide-id="finance-rep-patient-debt" v-if="receivables.patientDebt" class="q-pa-sm text-caption text-grey-8">
        {{ $tr('Борг пацієнтів у касі: {0} замовлень на {1} грн.', [receivables.patientDebt.orders, money(receivables.patientDebt.amount)]) }}
      </div>
    </div>

    <div class="medlink-card">
      <div class="section-title q-pa-sm">{{ $tr('Маржа з урахуванням собівартості зовнішніх досліджень') }}</div>
      <q-banner data-guide-id="finance-rep-margin-note" v-if="margin.totals" dense class="bg-blue-grey-1 text-blue-grey-10 q-mx-sm" rounded>
        {{ $tr('Вартість реагентів у ЛІС не ведеться й до маржі не входить. Собівартість — за прайсом лабораторій-виконавців.') }}
      </q-banner>
      <div data-guide-id="finance-rep-margin-totals" v-if="margin.totals" class="row q-col-gutter-md q-pa-sm" data-testid="marginTotals">
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Виручка') }}</div><div class="text-h6">{{ money(margin.totals.revenue) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Собівартість send-out') }}</div><div class="text-h6">{{ money(margin.totals.sendOutCost) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Маржа') }}</div><div class="text-h6">{{ money(margin.totals.margin) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Маржа, %') }}</div><div class="text-h6">{{ margin.totals.marginPct }}</div></div>
      </div>
      <q-table data-guide-id="finance-rep-margin-table" :data="margin.byService || []" :columns="marginColumns" row-key="code" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Немає даних за період')" />
      <q-table data-guide-id="finance-rep-margin-performers" :data="margin.byPerformer || []" :columns="perfColumns" row-key="performerId" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Зовнішніх досліджень за період немає')" />
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';

const GROUPS = { payer: _tr('платниками'), program: _tr('програмами'), service: _tr('послугами'), point: _tr('пунктами') };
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
        { name: 'label', label: _tr('Розріз'), field: 'label', align: 'left' },
        col('orders', _tr('Замовлень'), 'orders'), col('lines', _tr('Позицій'), 'lines'),
        col('amount', _tr('Нараховано, грн'), r => money(r.amount)), col('payerAmount', _tr('Платник, грн'), r => money(r.payerAmount)), col('patientAmount', _tr('Пацієнт, грн'), r => money(r.patientAmount))
      ],
      rcvColumns: [
        { name: 'payer', label: _tr('Платник'), field: r => r.payerName, align: 'left' },
        col('invoiced', _tr('Виставлено, грн'), r => money(r.invoiced)), col('paid', _tr('Сплачено, грн'), r => money(r.paid)), col('outstanding', _tr('Борг, грн'), r => money(r.outstanding)),
        col('a1', _tr('0–30 діб'), r => money(r.age0_30)), col('a2', '31–60', r => money(r.age31_60)), col('a3', '61–90', r => money(r.age61_90)), col('a4', '90+', r => money(r.age90plus)),
        col('notInvoiced', _tr('Ще не виставлено, грн'), r => money(r.notInvoiced))
      ],
      marginColumns: [
        { name: 'name', label: _tr('Послуга'), field: r => `${r.code} · ${r.name}`, align: 'left' },
        col('revenue', _tr('Виручка, грн'), r => money(r.revenue)), col('cost', _tr('Собівартість, грн'), r => money(r.sendOutCost)), col('margin', _tr('Маржа, грн'), r => money(r.margin))
      ],
      perfColumns: [
        { name: 'performer', label: _tr('Лабораторія-виконавець'), field: 'performerName', align: 'left' },
        col('tests', _tr('Досліджень'), 'tests'), col('cost', _tr('Собівартість, грн'), r => money(r.cost)), col('withoutPrice', _tr('Без ціни у прайсі'), 'withoutPrice')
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
