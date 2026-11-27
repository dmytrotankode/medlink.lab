<template>
  <div data-testid="partnerSettlementsTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">Взаєморозрахунки з партнерами: клієнти ↔ референс-лабораторії</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-partners-from" v-model="from" dense outlined type="date" label="З" @input="load" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-partners-to" v-model="to" dense outlined type="date" label="По" @input="load" /></div>
      </div>
      <div v-if="data" class="row q-col-gutter-sm q-px-sm q-pb-sm" data-testid="partnerTotals">
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Дебіторка клієнтів</div><div class="text-h6" data-testid="receivable">{{ money(data.totals.receivable) }} грн</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Кредиторка (референс-лабораторії)</div><div class="text-h6">{{ money(data.totals.payable) }} грн</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Чиста позиція</div><div class="text-h6" :class="data.totals.netPosition >= 0 ? 'text-positive' : 'text-negative'" data-testid="netPosition">{{ money(data.totals.netPosition) }} грн</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">Не виставлено клієнтам</div><div class="text-h6">{{ money(notInvoiced) }} грн</div></div>
      </div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">Клієнти (пункти забору, клініки-партнери)</div>
      <q-table data-guide-id="finance-partners-clients" :data="clients" :columns="clientColumns" row-key="payerId" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="За період замовлень клієнтів немає" />
    </div>

    <div class="medlink-card">
      <div class="section-title q-pa-sm">Референс-лабораторії та акти виконаних робіт</div>
      <q-table data-guide-id="finance-partners-performers" :data="performers" :columns="performerColumns" row-key="performerId" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="Зовнішніх лабораторій немає">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-partners-act" flat dense color="primary" icon="description" label="Акт" :data-testid="`actOpen-${props.row.performerId}`" @click="openAct(props.row)" />
            <q-btn data-guide-id="finance-partners-act-print" flat dense color="primary" icon="print" @click="printAct(props.row)"><q-tooltip>Друк акта</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="actOpen">
      <q-card style="min-width: 640px; max-width: 95vw" data-testid="actView">
        <q-card-section class="text-h6">Акт виконаних робіт · {{ act && act.performer.name }}</q-card-section>
        <q-card-section v-if="act" class="q-pt-none">
          <q-table :data="act.lines" :columns="actColumns" row-key="testCode" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="За період відправлень немає" />
          <div class="q-mt-sm text-caption">
            Обсяг {{ act.volume }} · за прайсом виконавця <b>{{ money(act.amount) }}</b> грн · виставлено {{ money(act.billed) }} · сплачено {{ money(act.paid) }} · залишок до сплати <b>{{ money(act.outstanding) }}</b> грн
          </div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Закрити" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';

const money = v => (v === null || v === undefined ? '—' : Number(v).toFixed(2));

export default {
  name: 'PartnerSettlementsTab',
  mixins: [apiMixin],
  data () {
    const d = new Date(); const iso = x => new Date(x.getTime() - x.getTimezoneOffset() * 60000).toISOString().substring(0, 10);
    return {
      from: iso(new Date(d.getFullYear(), d.getMonth() - 2, 1)), to: iso(d), data: null, actOpen: false, act: null,
      clientColumns: [
        { name: 'name', label: 'Клієнт', field: 'name', align: 'left' },
        { name: 'orders', label: 'Замовлень', field: 'orders', align: 'right' },
        { name: 'tests', label: 'Показників', field: 'tests', align: 'right' },
        { name: 'amount', label: 'Нараховано, грн', field: r => money(r.amount), align: 'right' },
        { name: 'invoiced', label: 'Виставлено, грн', field: r => money(r.invoiced), align: 'right' },
        { name: 'paid', label: 'Сплачено, грн', field: r => money(r.paid), align: 'right' },
        { name: 'receivable', label: 'Заборгованість, грн', field: r => money(r.receivable), align: 'right' },
        { name: 'notInvoiced', label: 'Ще не виставлено, грн', field: r => money(r.notInvoiced), align: 'right' }
      ],
      performerColumns: [
        { name: 'name', label: 'Лабораторія', field: 'name', align: 'left' },
        { name: 'items', label: 'Показників', field: 'items', align: 'right' },
        { name: 'byRegistry', label: 'За реєстрами, грн', field: r => money(r.byRegistry), align: 'right' },
        { name: 'billed', label: 'Виставлено, грн', field: r => money(r.billed), align: 'right' },
        { name: 'paid', label: 'Сплачено, грн', field: r => money(r.paid), align: 'right' },
        { name: 'payable', label: 'До сплати, грн', field: r => money(r.payable), align: 'right' },
        { name: 'actions', label: '', align: 'right' }
      ],
      actColumns: [
        { name: 'code', label: 'Код', field: 'testCode', align: 'left' },
        { name: 'name', label: 'Показник', field: 'testName', align: 'left' },
        { name: 'volume', label: 'Обсяг', field: 'volume', align: 'right' },
        { name: 'unitCost', label: 'Ціна, грн', field: r => money(r.unitCost), align: 'right' },
        { name: 'amount', label: 'Сума, грн', field: r => money(r.amount), align: 'right' }
      ]
    };
  },
  computed: {
    clients () { return (this.data && this.data.clients) || []; },
    performers () { return (this.data && this.data.performers) || []; },
    notInvoiced () { return this.clients.reduce((s, c) => s + (c.notInvoiced || 0), 0); }
  },
  created () { this.load(); },
  methods: {
    money,
    async load () { const r = await this.callApi(() => this.$api.partnerSettlements({ from: this.from, to: this.to })); if (r) this.data = r; },
    async openAct (row) { const r = await this.callApi(() => this.$api.performerAct(row.performerId, { from: this.from, to: this.to }), { loading: false }); if (r) { this.act = r; this.actOpen = true; } },
    printAct (row) { this.$openApiFile(this.$api.performerActHtmlUrl(row.performerId, { from: this.from, to: this.to })); }
  }
};
</script>
