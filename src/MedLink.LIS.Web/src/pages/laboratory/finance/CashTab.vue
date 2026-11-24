<template>
  <div data-testid="cashTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm">
        <div class="section-title col">Каси</div>
        <q-btn data-guide-id="finance-cash-register-add" v-if="canEditRegister" unelevated dense color="primary" icon="add" label="Нова каса" data-testid="registerAdd" @click="openRegister()" />
      </div>
      <q-table data-guide-id="finance-cash-registers" :data="registers" :columns="regColumns" row-key="id" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" no-data-label="Кас ще немає — адміністратор додає касу з режимом фіскалізації" data-testid="registerTable">
        <template v-slot:body-cell-mode="props"><q-td :props="props">{{ modeLabel(props.row.fiscalMode) }}<span v-if="props.row.fiscalNumber" class="text-grey-7"> · № {{ props.row.fiscalNumber }}</span></q-td></template>
        <template v-slot:body-cell-shift="props">
          <q-td :props="props">
            <q-chip data-guide-id="finance-cash-shift-open-chip" v-if="props.row.openShift" dense square color="green-2">Зміна {{ props.row.openShift.number }} з {{ formatDateTime(props.row.openShift.openedAt) }}</q-chip>
            <span v-else class="text-grey-6">зміну не відкрито</span>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-shift-open" v-if="!props.row.openShift && props.row.isActive" flat dense color="primary" icon="play_arrow" label="Відкрити зміну" data-testid="shiftOpen" @click="openShift(props.row)" />
            <q-btn data-guide-id="finance-cash-shift-close" v-if="props.row.openShift" flat dense color="negative" icon="stop" label="Закрити зміну" data-testid="shiftClose" @click="openClose(props.row.openShift)" />
            <q-btn data-guide-id="finance-cash-register-edit" v-if="canEditRegister" flat dense round size="sm" icon="edit" color="grey-8" aria-label="Змінити касу" @click="openRegister(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">Зміни та Z-звіти</div>
      <q-table data-guide-id="finance-cash-shifts" :data="shifts" :columns="shiftColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" no-data-label="Змін ще не було" data-testid="shiftTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="props.row.status === 'OPEN' ? 'green-2' : 'blue-grey-1'">{{ props.row.status === 'OPEN' ? 'Відкрита' : 'Закрита' }}</q-chip></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-shift-receipts" flat dense round size="sm" icon="receipt" color="primary" aria-label="Фіскальні чеки зміни" @click="showReceipts(props.row)"><q-tooltip>Фіскальні чеки зміни</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-zreport" v-if="props.row.status === 'CLOSED'" flat dense round size="sm" icon="summarize" color="primary" aria-label="Z-звіт" @click="showZ(props.row)"><q-tooltip>Z-звіт</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm">
        <div class="section-title col">Фіскальні чеки РРО/ПРРО{{ receiptShift ? ` · зміна ${receiptShift.number}` : '' }}</div>
        <q-select data-guide-id="finance-cash-receipt-f-status" v-model="receiptStatus" :options="receiptStatusOptions" emit-value map-options clearable dense outlined label="Стан" style="min-width: 220px" @input="loadReceipts" />
      </div>
      <div class="q-px-sm text-caption text-grey-7">Чек пробивається на пристрої РРО/ПРРО; тут вносять його фіскальний номер. Живих викликів фіскальних сервісів немає — адаптер підключається окремо.</div>
      <q-table data-guide-id="finance-cash-receipts" :data="receipts" :columns="receiptColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" no-data-label="Чеків немає" data-testid="receiptTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="receiptColor(props.row.status)">{{ receiptLabel(props.row.status) }}</q-chip><span v-if="props.row.errorText" class="text-negative text-caption"> {{ props.row.errorText }}</span></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-receipt-confirm" v-if="['PENDING', 'FAILED'].includes(props.row.status)" flat dense round size="sm" icon="check" color="green-8" aria-label="Внести фіскальний номер" @click="askNumber(props.row)"><q-tooltip>Внести фіскальний номер</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-receipt-fail" v-if="props.row.status === 'PENDING'" flat dense round size="sm" icon="error_outline" color="negative" aria-label="Позначити помилку" @click="askFail(props.row)"><q-tooltip>Позначити помилку фіскалізації</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-receipt-retry" v-if="props.row.status === 'FAILED'" flat dense round size="sm" icon="replay" color="primary" aria-label="Повторити" @click="retry(props.row)"><q-tooltip>Повторити через адаптер</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">Передача нарахувань у фінмодуль МІС</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-export-from" v-model="exp.from" dense outlined type="date" label="З" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-export-to" v-model="exp.to" dense outlined type="date" label="По" /></div>
        <div class="col-auto"><q-btn data-guide-id="finance-export-create" unelevated dense color="primary" icon="outbox" label="Сформувати пакет" :disable="!exp.from || !exp.to" data-testid="exportCreate" @click="createExport" /></div>
      </div>
      <q-table data-guide-id="finance-export-table" :data="exports" :columns="exportColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" no-data-label="Пакетів передачі ще немає" data-testid="exportTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="({ READY: 'amber-2', SENT: 'blue-2', CONFIRMED: 'green-2', CANCELLED: 'blue-grey-1' })[props.row.status]">{{ ({ READY: 'Готовий', SENT: 'Відправлений', CONFIRMED: 'Підтверджений', CANCELLED: 'Скасований' })[props.row.status] }}</q-chip></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-export-payload" flat dense round size="sm" icon="download" color="primary" type="a" :href="payloadUrl(props.row)" target="_blank" rel="noopener" aria-label="Вміст пакета"><q-tooltip>Вміст пакета (JSON)</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-sent" v-if="props.row.status === 'READY'" flat dense round size="sm" icon="send" color="primary" aria-label="Позначити відправленим" @click="exportAction(props.row, 'sent')"><q-tooltip>Позначити відправленим</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-confirm" v-if="props.row.status === 'SENT'" flat dense round size="sm" icon="done_all" color="green-8" aria-label="Підтвердити прийняття" @click="exportAction(props.row, 'confirm')"><q-tooltip>Підтвердити прийняття фінмодулем</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-cancel" v-if="canCancelExport && ['READY', 'SENT'].includes(props.row.status)" flat dense round size="sm" icon="undo" color="negative" aria-label="Скасувати пакет" @click="exportAction(props.row, 'cancel')"><q-tooltip>Скасувати пакет (повернути в чергу)</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <q-dialog v-model="registerOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">{{ register.id ? 'Каса' : 'Нова каса' }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input data-guide-id="finance-cash-dlg-code" v-model="register.code" dense outlined label="Код *" :disable="!!register.id" /></div>
            <div class="col-8"><q-input data-guide-id="finance-cash-dlg-name" v-model="register.name" dense outlined label="Назва *" /></div>
          </div>
          <q-select data-guide-id="finance-cash-dlg-mode" v-model="register.fiscalMode" :options="modeOptions" emit-value map-options dense outlined label="Фіскалізація *" />
          <q-input data-guide-id="finance-cash-dlg-fiscal-number" v-model="register.fiscalNumber" dense outlined label="Фіскальний номер РРО/ПРРО" :disable="register.fiscalMode === 'NONE'" />
          <q-select data-guide-id="finance-cash-dlg-adapter" v-model="register.adapterCode" :options="adapterOptions" emit-value map-options dense outlined label="Адаптер фіскалізації" />
          <q-toggle v-model="register.isActive" label="Каса активна" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-cash-dlg-save" unelevated color="primary" label="Зберегти" :disable="!register.code || !register.name" data-testid="registerSave" @click="saveRegister" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="openShiftDlg">
      <q-card style="min-width: 380px">
        <q-card-section class="text-h6">Відкрити зміну · {{ shiftRegister && shiftRegister.name }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-cash-dlg-opening" v-model.number="openingCash" dense outlined type="number" min="0" label="Готівка в касі на початок, грн" data-testid="openingCash" /></q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-open-save" unelevated color="primary" label="Відкрити" data-testid="shiftOpenSave" @click="doOpenShift" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="closeDlg">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">Закрити зміну {{ closing && closing.number }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input data-guide-id="finance-cash-dlg-actual" v-model.number="actualCash" dense outlined type="number" min="0" label="Готівка в касі за підрахунком, грн *" data-testid="actualCash" />
          <q-checkbox data-guide-id="finance-cash-dlg-force" v-model="force" label="Закрити, навіть якщо є чеки без фіскального номера" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-close-save" unelevated color="negative" label="Закрити зміну" :disable="actualCash === '' || actualCash === null" data-testid="shiftCloseSave" @click="doClose" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="zOpen">
      <q-card style="min-width: 460px" data-testid="zReport">
        <q-card-section class="text-h6">Z-звіт № {{ z.zNumber }} · {{ z.registerName }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-list dense>
            <q-item v-for="r in zRows" :key="r[0]"><q-item-section>{{ r[0] }}</q-item-section><q-item-section side class="text-weight-medium">{{ r[1] }}</q-item-section></q-item>
          </q-list>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Закрити" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="textDlg">
      <q-card style="min-width: 400px">
        <q-card-section class="text-h6">{{ textTitle }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-cash-dlg-text" v-model="textValue" dense outlined autofocus :label="textLabel" @keyup.enter="doText" /></q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-text-save" unelevated color="primary" label="Підтвердити" :disable="!textValue.trim()" @click="doText" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import { formatDateTime } from '../../../utils/format';

const MODES = { NONE: 'Без фіскалізації', RRO: 'РРО', PRRO: 'ПРРО' };
const RECEIPT_STATUS = { NOT_REQUIRED: 'Не потрібен', PENDING: 'Очікує фіскалізації', FISCALIZED: 'Фіскалізовано', FAILED: 'Помилка' };
const money = v => (v === null || v === undefined ? '—' : Number(v).toFixed(2));

export default {
  name: 'CashTab',
  mixins: [apiMixin],
  data () {
    const today = new Date().toISOString().substring(0, 10);
    return {
      registers: [], shifts: [], receipts: [], exports: [], adapters: [], receiptShift: null, receiptStatus: null,
      modeOptions: Object.entries(MODES).map(([value, label]) => ({ value, label })),
      receiptStatusOptions: Object.entries(RECEIPT_STATUS).map(([value, label]) => ({ value, label })),
      registerOpen: false, register: {},
      openShiftDlg: false, shiftRegister: null, openingCash: 0,
      closeDlg: false, closing: null, actualCash: '', force: false,
      zOpen: false, z: {},
      textDlg: false, textTitle: '', textLabel: '', textValue: '', textAction: null,
      exp: { from: today, to: today },
      regColumns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left' },
        { name: 'name', label: 'Назва', field: 'name', align: 'left' },
        { name: 'mode', label: 'Фіскалізація', align: 'left' },
        { name: 'adapter', label: 'Адаптер', field: 'adapterCode', align: 'left' },
        { name: 'shift', label: 'Зміна', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      shiftColumns: [
        { name: 'number', label: 'Зміна', field: 'number', align: 'left' },
        { name: 'register', label: 'Каса', field: 'registerName', align: 'left' },
        { name: 'openedAt', label: 'Відкрито', field: r => formatDateTime(r.openedAt), align: 'left' },
        { name: 'closedAt', label: 'Закрито', field: r => (r.closedAt ? formatDateTime(r.closedAt) : '—'), align: 'left' },
        { name: 'cash', label: 'Готівка, грн', field: r => money(r.salesCash), align: 'right' },
        { name: 'card', label: 'Картка, грн', field: r => money(r.salesCard), align: 'right' },
        { name: 'refunds', label: 'Повернення, грн', field: r => money(r.refunds), align: 'right' },
        { name: 'unf', label: 'Без фіск. №', field: 'unfiscalized', align: 'right' },
        { name: 'z', label: 'Z №', field: r => r.zReportNumber || '—', align: 'right' },
        { name: 'status', label: 'Стан', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      receiptColumns: [
        { name: 'receipt', label: 'Квитанція', field: 'receiptNumber', align: 'left' },
        { name: 'kind', label: 'Тип', field: r => (r.kind === 'REFUND' ? 'Повернення' : 'Продаж'), align: 'left' },
        { name: 'amount', label: 'Сума, грн', field: r => money(r.amount), align: 'right' },
        { name: 'method', label: 'Спосіб', field: 'method', align: 'left' },
        { name: 'fiscal', label: 'Фіскальний №', field: r => r.fiscalNumber || '—', align: 'left' },
        { name: 'status', label: 'Стан', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      exportColumns: [
        { name: 'number', label: 'Пакет', field: 'number', align: 'left' },
        { name: 'period', label: 'Період', field: r => `${formatDateTime(r.periodFrom).substring(0, 10)} – ${formatDateTime(r.periodTo).substring(0, 10)}`, align: 'left' },
        { name: 'charges', label: 'Нарахувань', field: r => `${r.chargesCount} · ${money(r.chargesAmount)} грн`, align: 'right' },
        { name: 'payments', label: 'Оплат', field: r => `${r.paymentsCount} · ${money(r.paymentsAmount)} грн`, align: 'right' },
        { name: 'ref', label: 'Реф. фінмодуля', field: r => r.externalRef || '—', align: 'left' },
        { name: 'status', label: 'Стан', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canEditRegister () { return getOperationAccessLevel(this.rights, 'CashRegisterEdit') > 0; },
    canCancelExport () { return getOperationAccessLevel(this.rights, 'FinanceExportCancel') > 0; },
    adapterOptions () { return this.adapters.map(a => ({ value: a.code, label: a.caption })); },
    zRows () {
      const z = this.z;
      return [
        ['Зміна', z.shiftNumber], ['Фіскалізація', `${MODES[z.fiscalMode] || z.fiscalMode}${z.fiscalNumber ? ' · ' + z.fiscalNumber : ''}`],
        ['Відкрито', formatDateTime(z.openedAt)], ['Закрито', formatDateTime(z.closedAt)], ['Готівка на початок', money(z.openingCash)],
        ['Продажі готівкою', money(z.salesCash)], ['Продажі карткою', money(z.salesCard)], ['Продажі переказом', money(z.salesTransfer)],
        ['Повернення', money(z.refundsTotal)], ['Чистий оборот', money(z.netTotal)], ['Чеків без фіскального номера', z.unfiscalized],
        ['Очікувана готівка', money(z.expectedCash)], ['Готівка за підрахунком', money(z.actualCash)], ['Розбіжність', money(z.difference)]
      ];
    }
  },
  created () { this.loadAll(); },
  methods: {
    formatDateTime,
    modeLabel (m) { return MODES[m] || m; },
    receiptLabel (s) { return RECEIPT_STATUS[s] || s; },
    receiptColor (s) { return ({ NOT_REQUIRED: 'blue-grey-1', PENDING: 'amber-2', FISCALIZED: 'green-2', FAILED: 'red-2' })[s] || 'grey-3'; },
    payloadUrl (row) { return this.$api.financeExportPayloadUrl(row.id); },
    async loadAll () {
      this.loading = true;
      await Promise.allSettled([this.loadRegisters(), this.loadShifts(), this.loadReceipts(), this.loadExports(), this.loadAdapters()]);
      this.loading = false;
    },
    async loadAdapters () { try { this.adapters = this.asList(await this.$api.cashAdapters()); } catch (e) { this.adapters = []; } },
    async loadRegisters () { try { this.registers = this.asList(await this.$api.cashRegisters(true)); } catch (e) { this.notifyError(e); } },
    async loadShifts () {
      try {
        this.shifts = this.asList(await this.$api.cashShifts({})).map(s => ({ ...s, refunds: s.refunds }));
      } catch (e) { this.notifyError(e); }
    },
    async loadReceipts () { try { this.receipts = this.asList(await this.$api.fiscalReceipts({ status: this.receiptStatus, shiftId: this.receiptShift && this.receiptShift.id })); } catch (e) { this.notifyError(e); } },
    async loadExports () { try { this.exports = this.asList(await this.$api.financeExports()); } catch (e) { this.exports = []; } },
    showReceipts (shift) { this.receiptShift = shift; this.loadReceipts(); },
    openRegister (row) { this.register = row ? { ...row } : { code: '', name: '', fiscalMode: 'NONE', fiscalNumber: '', adapterCode: 'MANUAL', isActive: true }; this.registerOpen = true; },
    async saveRegister () {
      const r = this.register;
      const ok = await this.callApi(() => this.$api.saveCashRegister(r.id, { code: r.code, name: r.name, fiscalMode: r.fiscalMode, fiscalNumber: r.fiscalNumber, adapterCode: r.adapterCode, isActive: r.isActive }), { success: 'Касу збережено', loading: false });
      if (ok) { this.registerOpen = false; this.loadRegisters(); }
    },
    openShift (reg) { this.shiftRegister = reg; this.openingCash = 0; this.openShiftDlg = true; },
    async doOpenShift () {
      const ok = await this.callApi(() => this.$api.openCashShift(this.shiftRegister.id, { openingCash: Number(this.openingCash) || 0 }), { success: 'Зміну відкрито', loading: false });
      if (ok) { this.openShiftDlg = false; this.loadAll(); }
    },
    openClose (shift) { this.closing = shift; this.actualCash = ''; this.force = false; this.closeDlg = true; },
    async doClose () {
      try {
        this.z = await this.$api.closeCashShift(this.closing.id, { actualCash: Number(this.actualCash), force: this.force });
        this.closeDlg = false; this.zOpen = true; this.notifyOk('Зміну закрито, Z-звіт сформовано'); this.loadAll();
      } catch (e) { this.notifyError(e); }
    },
    async showZ (shift) { const z = await this.callApi(() => this.$api.cashZReport(shift.id), { loading: false }); if (z) { this.z = z; this.zOpen = true; } },
    ask (title, label, action) { this.textTitle = title; this.textLabel = label; this.textValue = ''; this.textAction = action; this.textDlg = true; },
    askNumber (row) { this.ask('Фіскальний номер чека', 'Фіскальний номер з пристрою *', async v => { await this.$api.confirmFiscalReceipt(row.id, v); }); },
    askFail (row) { this.ask('Помилка фіскалізації', 'Причина *', async v => { await this.$api.failFiscalReceipt(row.id, v); }); },
    async doText () {
      try { await this.textAction(this.textValue.trim()); this.textDlg = false; this.notifyOk('Збережено'); this.loadAll(); } catch (e) { this.notifyError(e); }
    },
    async retry (row) { await this.callApi(() => this.$api.retryFiscalReceipt(row.id), { success: 'Повторну спробу виконано', loading: false }); this.loadAll(); },
    async createExport () {
      const ok = await this.callApi(() => this.$api.createFinanceExport({ from: this.exp.from, to: this.exp.to }), { success: 'Пакет передачі сформовано', loading: false });
      if (ok) this.loadExports();
    },
    async exportAction (row, action) {
      const labels = { sent: 'Пакет позначено відправленим', confirm: 'Прийняття підтверджено', cancel: 'Пакет скасовано, дані повернуто в чергу' };
      await this.callApi(() => this.$api.financeExportAction(row.id, action), { success: labels[action], loading: false });
      this.loadExports();
    }
  }
};
</script>
