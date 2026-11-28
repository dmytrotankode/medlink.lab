<template>
  <div data-testid="settlementsTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">{{ $tr('Взаєморозрахунки з лабораторіями-виконавцями') }}</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-settle-from" v-model="from" dense outlined type="date" :label="$tr('З')" @input="loadSettlements" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-settle-to" v-model="to" dense outlined type="date" :label="$tr('По')" @input="loadSettlements" /></div>
      </div>
      <q-table data-guide-id="finance-settle-table" :data="settlements" :columns="settleColumns" row-key="performerId" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Відправлень і рахунків за період немає')" data-testid="settleTable" />
    </div>

    <div class="medlink-card">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">{{ $tr('Рахунки виконавців') }}</div>
        <div class="col-12 col-md-3"><q-select data-guide-id="finance-inv-f-performer" v-model="performerId" :options="performerOptions" emit-value map-options clearable dense outlined :label="$tr('Лабораторія')" @input="loadInvoices" /></div>
        <div class="col-12 col-md-3"><q-select data-guide-id="finance-inv-f-status" v-model="status" :options="statusOptions" emit-value map-options clearable dense outlined :label="$tr('Стан')" @input="loadInvoices" /></div>
        <div class="col-auto"><q-btn data-guide-id="finance-inv-add" unelevated dense color="primary" icon="add" :label="$tr('Внести рахунок')" data-testid="invoiceAdd" @click="openCreate" /></div>
      </div>
      <q-table data-guide-id="finance-inv-table" :data="invoices" :columns="invColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Рахунків виконавців ще немає')" data-testid="invoiceTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="color(props.row.status)">{{ STATUSES[props.row.status] }}</q-chip></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-inv-open" flat dense round size="sm" icon="visibility" color="grey-8" :aria-label="$tr('Рядки рахунку')" @click="openInvoice(props.row)"><q-tooltip>{{ $tr('Рядки та результат звірки') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-inv-reconcile" v-if="['RECEIVED', 'DISPUTED', 'RECONCILED'].includes(props.row.status)" flat dense round size="sm" icon="compare_arrows" color="primary" :aria-label="$tr('Звірити з реєстрами')" @click="reconcile(props.row)"><q-tooltip>{{ $tr('Звірити з реєстрами send-out') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-inv-resolve" v-if="props.row.status === 'DISPUTED'" flat dense round size="sm" icon="gavel" color="orange-9" :aria-label="$tr('Прийняти розбіжність')" @click="ask(props.row, 'resolve')"><q-tooltip>{{ $tr('Прийняти розбіжність із причиною') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-inv-pay" v-if="props.row.status === 'RECONCILED'" flat dense round size="sm" icon="payments" color="green-8" :aria-label="$tr('Оплатити')" @click="ask(props.row, 'pay')"><q-tooltip>{{ $tr('Позначити оплаченим') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-inv-cancel" v-if="!['PAID', 'CANCELLED'].includes(props.row.status)" flat dense round size="sm" icon="block" color="negative" :aria-label="$tr('Анулювати')" @click="ask(props.row, 'cancel')"><q-tooltip>{{ $tr('Анулювати рахунок') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <q-dialog v-model="createOpen" persistent>
      <q-card style="min-width: 720px; max-width: 95vw">
        <q-card-section class="text-h6">{{ $tr('Рахунок лабораторії-виконавця') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-12 col-md-5"><q-select data-guide-id="finance-inv-dlg-performer" v-model="form.performerId" :options="performerOptions" emit-value map-options dense outlined :label="$tr('Лабораторія *')" /></div>
            <div class="col-6 col-md-3"><q-input data-guide-id="finance-inv-dlg-number" v-model="form.number" dense outlined :label="$tr('№ рахунку *')" /></div>
            <div class="col-6 col-md-4"><q-input data-guide-id="finance-inv-dlg-date" v-model="form.invoiceDate" dense outlined type="date" :label="$tr('Дата рахунку')" /></div>
            <div class="col-6 col-md-3"><q-input data-guide-id="finance-inv-dlg-from" v-model="form.periodFrom" dense outlined type="date" :label="$tr('Період з')" /></div>
            <div class="col-6 col-md-3"><q-input data-guide-id="finance-inv-dlg-to" v-model="form.periodTo" dense outlined type="date" :label="$tr('Період по')" /></div>
            <div class="col-12 col-md-3"><q-input data-guide-id="finance-inv-dlg-amount" :value="linesTotal.toFixed(2)" dense outlined readonly :label="$tr('Сума рахунку, грн')" :hint="$tr('Сума рядків')" /></div>
          </div>
          <div class="text-caption text-grey-8">{{ $tr('Рядки рахунку: номер замовлення у виконавця (з реєстру send-out) і код його послуги — за ними знаходиться проба.') }}</div>
          <div v-for="(l, i) in form.lines" :key="i" class="row q-col-gutter-xs items-center">
            <div class="col-4"><q-input data-guide-id="finance-inv-dlg-line-order" v-model="l.externalOrderNumber" dense outlined :label="$tr('№ замовлення у виконавця')" /></div>
            <div class="col-3"><q-input data-guide-id="finance-inv-dlg-line-code" v-model="l.externalCode" dense outlined :label="$tr('Код послуги')" /></div>
            <div class="col-3"><q-input data-guide-id="finance-inv-dlg-line-amount" v-model.number="l.amount" dense outlined type="number" min="0" :label="$tr('Сума, грн')" /></div>
            <div class="col-2"><q-btn flat dense round icon="delete" color="negative" :aria-label="$tr('Прибрати рядок')" @click="form.lines.splice(i, 1)" /></div>
          </div>
          <q-btn data-guide-id="finance-inv-dlg-add-line" flat dense color="primary" icon="add" :label="$tr('Додати рядок')" @click="form.lines.push({ externalOrderNumber: '', externalCode: '', amount: 0 })" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="finance-inv-dlg-save" unelevated color="primary" :label="$tr('Зберегти')" :disable="!form.performerId || !form.number || !form.lines.length" data-testid="invoiceSave" @click="create" />
        </q-card-actions>
      </q-card>
    </q-dialog>
    <q-dialog v-model="viewOpen">
      <q-card style="min-width: 760px; max-width: 95vw" data-testid="invoiceView">
        <q-card-section class="text-h6">{{ $tr('Рахунок № {0} · {1}', [view.number, view.performerName]) }}</q-card-section>
        <q-card-section class="q-pt-none text-caption">{{ $tr('Сума {0} грн · за реєстрами й прайсом виконавця {1} грн · розбіжність {2} грн', [money(view.amount), money(view.expectedAmount), money(view.difference)]) }}<span v-if="view.resolveReason"> {{ $tr('· прийнято: {0}', [view.resolveReason]) }}</span></q-card-section>
        <q-card-section class="q-pt-none">
          <q-table data-guide-id="finance-inv-lines" :data="view.lines || []" :columns="lineColumns" row-key="id" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }">
            <template v-slot:body-cell-match="props"><q-td :props="props"><q-chip dense square :color="matchColor(props.row.matchStatus)">{{ MATCH[props.row.matchStatus] }}</q-chip></q-td></template>
          </q-table>
          <div data-guide-id="finance-inv-unbilled" v-if="unbilled.length" class="q-mt-sm text-caption text-orange-10">{{ $tr('Є проби в реєстрах, яких виконавець не виставив: {0} (очікувано {1} грн).', [unbilled.length, money(unbilledExpected)]) }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="askOpen">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ askTitle }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-inv-dlg-ask" v-model="askValue" dense outlined autofocus :label="askLabel" /></q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn data-guide-id="finance-inv-dlg-ask-save" unelevated color="primary" :label="$tr('Підтвердити')" :disable="askKind !== 'pay' && !askValue.trim()" @click="doAsk" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { formatDate } from '../../../utils/format';

const STATUSES = { RECEIVED: _tr('Внесено'), RECONCILED: _tr('Звірено'), DISPUTED: _tr('Розбіжності'), PAID: _tr('Оплачено'), CANCELLED: _tr('Анульовано') };
const MATCH = { PENDING: _tr('Не звірено'), MATCHED: _tr('Збігається'), AMOUNT_DIFF: _tr('Інша сума'), NOT_IN_REGISTRY: _tr('Немає в реєстрі'), NOT_PAYABLE: _tr('Не підлягає оплаті'), DUPLICATE: _tr('Дубль') };
const money = v => (v === null || v === undefined ? '—' : Number(v).toFixed(2));

export default {
  name: 'SettlementsTab',
  mixins: [apiMixin],
  data () {
    const d = new Date(); const iso = x => new Date(x.getTime() - x.getTimezoneOffset() * 60000).toISOString().substring(0, 10);
    return {
      STATUSES, MATCH, from: iso(new Date(d.getFullYear(), d.getMonth() - 2, 1)), to: iso(d), settlements: [], invoices: [], performers: [],
      performerId: null, status: null, statusOptions: Object.entries(STATUSES).map(([value, label]) => ({ value, label })),
      createOpen: false, form: { lines: [] }, viewOpen: false, view: {}, unbilled: [], unbilledExpected: 0,
      askOpen: false, askKind: '', askTitle: '', askLabel: '', askValue: '', askRow: null,
      settleColumns: [
        { name: 'performer', label: _tr('Лабораторія'), field: 'performerName', align: 'left' },
        { name: 'items', label: _tr('Проб/показників'), field: 'items', align: 'right' },
        { name: 'byRegistry', label: _tr('За реєстрами, грн'), field: r => money(r.byRegistry), align: 'right' },
        { name: 'billed', label: _tr('Виставлено, грн'), field: r => money(r.billed), align: 'right' },
        { name: 'paid', label: _tr('Сплачено, грн'), field: r => money(r.paid), align: 'right' },
        { name: 'outstanding', label: _tr('До сплати, грн'), field: r => money(r.outstanding), align: 'right' },
        { name: 'disputed', label: _tr('З розбіжностями'), field: 'disputed', align: 'right' },
        { name: 'notYetBilled', label: _tr('Ще не виставлено, грн'), field: r => money(r.notYetBilled), align: 'right' }
      ],
      invColumns: [
        { name: 'number', label: '№', field: 'number', align: 'left', sortable: true },
        { name: 'performer', label: _tr('Лабораторія'), field: 'performerName', align: 'left' },
        { name: 'date', label: _tr('Дата'), field: r => formatDate(r.invoiceDate), align: 'left' },
        { name: 'amount', label: _tr('Сума, грн'), field: r => money(r.amount), align: 'right' },
        { name: 'expected', label: _tr('За реєстрами, грн'), field: r => (r.reconciledAt ? money(r.expectedAmount) : '—'), align: 'right' },
        { name: 'diff', label: _tr('Розбіжність, грн'), field: r => (r.reconciledAt ? money(r.difference) : '—'), align: 'right' },
        { name: 'paid', label: _tr('Оплачено'), field: r => (r.paidAt ? formatDate(r.paidAt) : '—'), align: 'left' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      lineColumns: [
        { name: 'order', label: _tr('№ у виконавця'), field: r => r.externalOrderNumber || '—', align: 'left' },
        { name: 'code', label: _tr('Код'), field: r => r.externalCode || '—', align: 'left' },
        { name: 'desc', label: _tr('Опис'), field: r => r.description || '', align: 'left' },
        { name: 'amount', label: _tr('Рахунок, грн'), field: r => money(r.amount), align: 'right' },
        { name: 'expected', label: _tr('За прайсом, грн'), field: r => money(r.expectedAmount), align: 'right' },
        { name: 'match', label: _tr('Звірка'), align: 'left' }
      ]
    };
  },
  computed: {
    performerOptions () { return this.performers.filter(p => p.kind === 'EXTERNAL' || !p.kind).map(p => ({ value: p.id, label: p.name })); },
    linesTotal () { return (this.form.lines || []).reduce((s, l) => s + (Number(l.amount) || 0), 0); }
  },
  created () { this.loadPerformers(); this.loadSettlements(); this.loadInvoices(); },
  methods: {
    money,
    color (s) { return ({ RECEIVED: 'grey-3', RECONCILED: 'blue-2', DISPUTED: 'orange-3', PAID: 'green-2', CANCELLED: 'blue-grey-1' })[s] || 'grey-3'; },
    matchColor (s) { return ({ MATCHED: 'green-2', AMOUNT_DIFF: 'orange-3', NOT_IN_REGISTRY: 'red-2', NOT_PAYABLE: 'red-2', DUPLICATE: 'red-2' })[s] || 'grey-3'; },
    async loadPerformers () { try { this.performers = this.asList(await this.$api.performers(false)); } catch (e) { this.performers = []; } },
    async loadSettlements () { const r = await this.callApi(() => this.$api.performerSettlements({ from: this.from, to: this.to }), { loading: false, silent: true }); this.settlements = (r && r.rows) || []; },
    async loadInvoices () { const r = await this.callApi(() => this.$api.performerInvoices({ performerId: this.performerId, status: this.status })); if (r !== undefined) this.invoices = this.asList(r); },
    openCreate () { this.form = { performerId: this.performerId, number: '', invoiceDate: '', periodFrom: '', periodTo: '', lines: [{ externalOrderNumber: '', externalCode: '', amount: 0 }] }; this.createOpen = true; },
    async create () {
      const f = this.form;
      const body = { performerId: f.performerId, number: f.number.trim(), invoiceDate: f.invoiceDate || null, periodFrom: f.periodFrom || null, periodTo: f.periodTo || null, amount: this.linesTotal, lines: f.lines.map(l => ({ externalOrderNumber: l.externalOrderNumber, externalCode: l.externalCode, amount: Number(l.amount) || 0 })) };
      const ok = await this.callApi(() => this.$api.createPerformerInvoice(body), { success: _tr('Рахунок внесено — запустіть звірку з реєстрами'), loading: false });
      if (ok) { this.createOpen = false; this.loadInvoices(); this.loadSettlements(); }
    },
    async openInvoice (row) { const r = await this.callApi(() => this.$api.performerInvoice(row.id), { loading: false }); if (r) { this.view = r; this.unbilled = []; this.unbilledExpected = 0; this.viewOpen = true; } },
    async reconcile (row) {
      const r = await this.callApi(() => this.$api.performerInvoiceAction(row.id, 'reconcile'), { success: _tr('Звірку виконано'), loading: false });
      if (r) { this.view = r.invoice; this.unbilled = r.unbilled || []; this.unbilledExpected = r.unbilledExpected || 0; this.viewOpen = true; this.loadInvoices(); this.loadSettlements(); }
    },
    ask (row, kind) {
      this.askRow = row; this.askKind = kind; this.askValue = '';
      this.askTitle = { resolve: _tr('Прийняти розбіжність'), pay: _tr('Позначити рахунок оплаченим'), cancel: _tr('Анулювати рахунок') }[kind];
      this.askLabel = { resolve: _tr('Причина (напр. акт розбіжностей) *'), pay: _tr('Платіжне доручення / реф. (за потреби)'), cancel: _tr('Причина *') }[kind];
      this.askOpen = true;
    },
    async doAsk () {
      const v = this.askValue.trim(); const k = this.askKind;
      const body = k === 'pay' ? { reference: v || null } : { reason: v };
      const ok = await this.callApi(() => this.$api.performerInvoiceAction(this.askRow.id, k, body), { success: ({ resolve: _tr('Розбіжність прийнято'), pay: _tr('Рахунок оплачено'), cancel: _tr('Рахунок анульовано') })[k], loading: false });
      if (ok) { this.askOpen = false; this.loadInvoices(); this.loadSettlements(); }
    }
  }
};
</script>
