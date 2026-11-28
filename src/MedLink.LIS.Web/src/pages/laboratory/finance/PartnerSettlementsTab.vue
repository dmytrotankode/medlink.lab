<template>
  <div data-testid="partnerSettlementsTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">{{ $tr('Взаєморозрахунки з партнерами: клієнти ↔ референс-лабораторії') }}</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-partners-from" v-model="from" dense outlined type="date" :label="$tr('З')" @input="load" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-partners-to" v-model="to" dense outlined type="date" :label="$tr('По')" @input="load" /></div>
      </div>
      <div v-if="data" class="row q-col-gutter-sm q-px-sm q-pb-sm" data-testid="partnerTotals">
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Дебіторка клієнтів') }}</div><div class="text-h6" data-testid="receivable">{{ $tr('{0} грн', [money(data.totals.receivable)]) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Кредиторка (референс-лабораторії)') }}</div><div class="text-h6">{{ $tr('{0} грн', [money(data.totals.payable)]) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Чиста позиція') }}</div><div class="text-h6" :class="data.totals.netPosition >= 0 ? 'text-positive' : 'text-negative'" data-testid="netPosition">{{ $tr('{0} грн', [money(data.totals.netPosition)]) }}</div></div>
        <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ $tr('Не виставлено клієнтам') }}</div><div class="text-h6">{{ $tr('{0} грн', [money(notInvoiced)]) }}</div></div>
      </div>
    </div>

    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">{{ $tr('Клієнти (пункти забору, клініки-партнери)') }}</div>
      <q-table data-guide-id="finance-partners-clients" :data="clients" :columns="clientColumns" row-key="payerId" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('За період замовлень клієнтів немає')" />
    </div>

    <div class="medlink-card">
      <div class="section-title q-pa-sm">{{ $tr('Референс-лабораторії та акти виконаних робіт') }}</div>
      <q-table data-guide-id="finance-partners-performers" :data="performers" :columns="performerColumns" row-key="performerId" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Зовнішніх лабораторій немає')">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-partners-act" flat dense color="primary" icon="description" :label="$tr('Акт')" :data-testid="`actOpen-${props.row.performerId}`" @click="openAct(props.row)" />
            <q-btn data-guide-id="finance-partners-act-print" flat dense color="primary" icon="print" @click="printAct(props.row)"><q-tooltip>{{ $tr('Друк акта') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="actOpen">
      <q-card style="min-width: 640px; max-width: 95vw" data-testid="actView">
        <q-card-section class="text-h6">{{ $tr('Акт виконаних робіт · {0}', [act && act.performer.name]) }}</q-card-section>
        <q-card-section v-if="act" class="q-pt-none">
          <q-table :data="act.lines" :columns="actColumns" row-key="testCode" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('За період відправлень немає')" />
          <div class="q-mt-sm text-caption">
            {{ $tr('Обсяг {0} · за прайсом виконавця', [act.volume]) }} <b>{{ money(act.amount) }}</b> {{ $tr('грн · виставлено {0} · сплачено {1} · залишок до сплати', [money(act.billed), money(act.paid)]) }} <b>{{ money(act.outstanding) }}</b> {{ $tr('грн') }}
          </div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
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
        { name: 'name', label: _tr('Клієнт'), field: 'name', align: 'left' },
        { name: 'orders', label: _tr('Замовлень'), field: 'orders', align: 'right' },
        { name: 'tests', label: _tr('Показників'), field: 'tests', align: 'right' },
        { name: 'amount', label: _tr('Нараховано, грн'), field: r => money(r.amount), align: 'right' },
        { name: 'invoiced', label: _tr('Виставлено, грн'), field: r => money(r.invoiced), align: 'right' },
        { name: 'paid', label: _tr('Сплачено, грн'), field: r => money(r.paid), align: 'right' },
        { name: 'receivable', label: _tr('Заборгованість, грн'), field: r => money(r.receivable), align: 'right' },
        { name: 'notInvoiced', label: _tr('Ще не виставлено, грн'), field: r => money(r.notInvoiced), align: 'right' }
      ],
      performerColumns: [
        { name: 'name', label: _tr('Лабораторія'), field: 'name', align: 'left' },
        { name: 'items', label: _tr('Показників'), field: 'items', align: 'right' },
        { name: 'byRegistry', label: _tr('За реєстрами, грн'), field: r => money(r.byRegistry), align: 'right' },
        { name: 'billed', label: _tr('Виставлено, грн'), field: r => money(r.billed), align: 'right' },
        { name: 'paid', label: _tr('Сплачено, грн'), field: r => money(r.paid), align: 'right' },
        { name: 'payable', label: _tr('До сплати, грн'), field: r => money(r.payable), align: 'right' },
        { name: 'actions', label: '', align: 'right' }
      ],
      actColumns: [
        { name: 'code', label: _tr('Код'), field: 'testCode', align: 'left' },
        { name: 'name', label: _tr('Показник'), field: 'testName', align: 'left' },
        { name: 'volume', label: _tr('Обсяг'), field: 'volume', align: 'right' },
        { name: 'unitCost', label: _tr('Ціна, грн'), field: r => money(r.unitCost), align: 'right' },
        { name: 'amount', label: _tr('Сума, грн'), field: r => money(r.amount), align: 'right' }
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
