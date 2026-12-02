<template>
  <div data-testid="cashTab">
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm">
        <div class="section-title col">{{ $tr('Каси') }}</div>
        <q-btn data-guide-id="finance-cash-register-add" v-if="canEditRegister" unelevated dense color="primary" icon="add" :label="$tr('Нова каса')" data-testid="registerAdd" @click="openRegister()" />
      </div>
      <q-table data-guide-id="finance-cash-registers" :data="registers" :columns="regColumns" row-key="id" dense flat :loading="loading" hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Кас ще немає — адміністратор додає касу з режимом фіскалізації')" data-testid="registerTable">
        <template v-slot:body-cell-mode="props"><q-td :props="props">{{ modeLabel(props.row.fiscalMode) }}<span v-if="props.row.fiscalNumber" class="text-grey-7"> · № {{ props.row.fiscalNumber }}</span></q-td></template>
        <template v-slot:body-cell-shift="props">
          <q-td :props="props">
            <q-chip data-guide-id="finance-cash-shift-open-chip" v-if="props.row.openShift" dense square color="green-2">{{ $tr('Зміна {0} з {1}', [props.row.openShift.number, formatDateTime(props.row.openShift.openedAt)]) }}</q-chip>
            <span v-else class="text-grey-6">{{ $tr('зміну не відкрито') }}</span>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-shift-open" v-if="!props.row.openShift && props.row.isActive" flat dense color="primary" icon="play_arrow" :label="$tr('Відкрити зміну')" data-testid="shiftOpen" @click="openShift(props.row)" />
            <q-btn data-guide-id="finance-cash-shift-close" v-if="props.row.openShift" flat dense color="negative" icon="stop" :label="$tr('Закрити зміну')" data-testid="shiftClose" @click="openClose(props.row.openShift)" />
            <q-btn data-guide-id="finance-cash-register-edit" v-if="canEditRegister" flat dense round size="sm" icon="edit" color="grey-8" :aria-label="$tr('Змінити касу')" @click="openRegister(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card q-mb-sm">
      <div class="section-title q-pa-sm">{{ $tr('Зміни та Z-звіти') }}</div>
      <q-table data-guide-id="finance-cash-shifts" :data="shifts" :columns="shiftColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Змін ще не було')" data-testid="shiftTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="props.row.status === 'OPEN' ? 'green-2' : 'blue-grey-1'">{{ props.row.status === 'OPEN' ? $tr('Відкрита') : $tr('Закрита') }}</q-chip></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-shift-receipts" flat dense round size="sm" icon="receipt" color="primary" :aria-label="$tr('Фіскальні чеки зміни')" @click="showReceipts(props.row)"><q-tooltip>{{ $tr('Фіскальні чеки зміни') }}</q-tooltip></q-btn>
            <q-btn flat dense round size="sm" icon="list_alt" color="primary" :aria-label="$tr('Звіт зміни')" :data-testid="`shiftReport-${props.row.number}`" @click="showReport(props.row)"><q-tooltip>{{ props.row.status === 'OPEN' ? $tr('X-звіт') : $tr('Звіт зміни') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-zreport" v-if="props.row.status === 'CLOSED'" flat dense round size="sm" icon="summarize" color="primary" :aria-label="$tr('Z-звіт')" @click="showZ(props.row)"><q-tooltip>{{ $tr('Z-звіт') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card q-mb-sm">
      <div class="row items-center q-pa-sm">
        <div class="section-title col">{{ $tr('Фіскальні чеки РРО/ПРРО{0}', [receiptShift ? (' ' + $tr('· зміна {0}', [receiptShift.number])) : '']) }}</div>
        <q-select data-guide-id="finance-cash-receipt-f-status" v-model="receiptStatus" :options="receiptStatusOptions" emit-value map-options clearable dense outlined :label="$tr('Стан')" style="min-width: 220px" @input="loadReceipts" />
      </div>
      <q-table data-guide-id="finance-cash-receipts" :data="receipts" :columns="receiptColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Чеків немає')" data-testid="receiptTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="receiptColor(props.row.status)">{{ receiptLabel(props.row.status) }}</q-chip><span v-if="props.row.errorText" class="text-negative text-caption"> {{ props.row.errorText }}</span></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-cash-receipt-confirm" v-if="['PENDING', 'FAILED'].includes(props.row.status)" flat dense round size="sm" icon="check" color="green-8" :aria-label="$tr('Внести фіскальний номер')" @click="askNumber(props.row)"><q-tooltip>{{ $tr('Внести фіскальний номер') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-receipt-fail" v-if="props.row.status === 'PENDING'" flat dense round size="sm" icon="error_outline" color="negative" :aria-label="$tr('Позначити помилку')" @click="askFail(props.row)"><q-tooltip>{{ $tr('Позначити помилку фіскалізації') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-cash-receipt-retry" v-if="props.row.status === 'FAILED'" flat dense round size="sm" icon="replay" color="primary" :aria-label="$tr('Повторити')" @click="retry(props.row)"><q-tooltip>{{ $tr('Повторити через адаптер') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <div class="medlink-card">
      <div class="row items-center q-pa-sm q-col-gutter-sm">
        <div class="section-title col-12 col-md">{{ $tr('Передача нарахувань у фінмодуль МІС') }}</div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-export-from" v-model="exp.from" dense outlined type="date" :label="$tr('З')" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="finance-export-to" v-model="exp.to" dense outlined type="date" :label="$tr('По')" /></div>
        <div class="col-auto"><q-btn data-guide-id="finance-export-create" unelevated dense color="primary" icon="outbox" :label="$tr('Сформувати пакет')" :disable="!exp.from || !exp.to" data-testid="exportCreate" @click="createExport" /></div>
      </div>
      <q-table data-guide-id="finance-export-table" :data="exports" :columns="exportColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Пакетів передачі ще немає')" data-testid="exportTable">
        <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="({ READY: 'amber-2', SENT: 'blue-2', CONFIRMED: 'green-2', CANCELLED: 'blue-grey-1' })[props.row.status]">{{ ({ READY: 'Готовий', SENT: 'Відправлений', CONFIRMED: 'Підтверджений', CANCELLED: 'Скасований' })[props.row.status] }}</q-chip></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-export-payload" flat dense round size="sm" icon="download" color="primary" type="a" :href="payloadUrl(props.row)" target="_blank" rel="noopener" :aria-label="$tr('Вміст пакета')"><q-tooltip>{{ $tr('Вміст пакета (JSON)') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-send" v-if="accounting && props.row.status === 'READY'" flat dense round size="sm" icon="cloud_upload" color="primary" :aria-label="$tr('Надіслати в бухгалтерію')" data-testid="exportSend" @click="exportAction(props.row, 'send')"><q-tooltip>{{ $tr('Надіслати в бухгалтерію') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-sync" v-if="accounting && props.row.status === 'SENT'" flat dense round size="sm" icon="sync" color="primary" :aria-label="$tr('Оновити стан з бухгалтерії')" data-testid="exportSync" @click="exportAction(props.row, 'sync')"><q-tooltip>{{ $tr('Оновити стан з бухгалтерії') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-sent" v-if="!accounting && props.row.status === 'READY'" flat dense round size="sm" icon="send" color="primary" :aria-label="$tr('Позначити відправленим')" @click="exportAction(props.row, 'sent')"><q-tooltip>{{ $tr('Позначити відправленим') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-confirm" v-if="!accounting && props.row.status === 'SENT'" flat dense round size="sm" icon="done_all" color="green-8" :aria-label="$tr('Підтвердити прийняття')" @click="exportAction(props.row, 'confirm')"><q-tooltip>{{ $tr('Підтвердити прийняття фінмодулем') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-export-cancel" v-if="canCancelExport && ['READY', 'SENT'].includes(props.row.status)" flat dense round size="sm" icon="undo" color="negative" :aria-label="$tr('Скасувати пакет')" @click="exportAction(props.row, 'cancel')"><q-tooltip>{{ $tr('Скасувати пакет (повернути в чергу)') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>
    <q-dialog v-model="registerOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">{{ register.id ? $tr('Каса') : $tr('Нова каса') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input data-guide-id="finance-cash-dlg-code" v-model="register.code" dense outlined :label="$tr('Код *')" :disable="!!register.id" /></div>
            <div class="col-8"><q-input data-guide-id="finance-cash-dlg-name" v-model="register.name" dense outlined :label="$tr('Назва *')" /></div>
          </div>
          <q-select data-guide-id="finance-cash-dlg-mode" v-model="register.fiscalMode" :options="modeOptions" emit-value map-options dense outlined :label="$tr('Фіскалізація *')" />
          <q-input data-guide-id="finance-cash-dlg-fiscal-number" v-model="register.fiscalNumber" dense outlined :label="$tr('Фіскальний номер РРО/ПРРО')" :disable="register.fiscalMode === 'NONE'" />
          <q-select data-guide-id="finance-cash-dlg-adapter" v-model="register.adapterCode" :options="adapterOptions" emit-value map-options dense outlined :label="$tr('Адаптер фіскалізації')" />
          <q-toggle v-model="register.isActive" :label="$tr('Каса активна')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="finance-cash-dlg-save" unelevated color="primary" :label="$tr('Зберегти')" :disable="!register.code || !register.name" data-testid="registerSave" @click="saveRegister" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="openShiftDlg">
      <q-card style="min-width: 380px">
        <q-card-section class="text-h6">{{ $tr('Відкрити зміну · {0}', [shiftRegister && shiftRegister.name]) }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-cash-dlg-opening" v-model.number="openingCash" dense outlined type="number" min="0" :label="$tr('Готівка в касі на початок, грн')" data-testid="openingCash" /></q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-open-save" unelevated color="primary" :label="$tr('Відкрити')" data-testid="shiftOpenSave" @click="doOpenShift" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="closeDlg">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ $tr('Закрити зміну {0}', [closing && closing.number]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input data-guide-id="finance-cash-dlg-actual" v-model.number="actualCash" dense outlined type="number" min="0" :label="$tr('Готівка в касі за підрахунком, грн *')" data-testid="actualCash" />
          <q-checkbox data-guide-id="finance-cash-dlg-force" v-model="force" :label="$tr('Закрити, навіть якщо є чеки без фіскального номера')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-close-save" unelevated color="negative" :label="$tr('Закрити зміну')" :disable="actualCash === '' || actualCash === null" data-testid="shiftCloseSave" @click="doClose" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="zOpen">
      <q-card style="min-width: 460px" data-testid="zReport">
        <q-card-section class="text-h6">{{ $tr('Z-звіт № {0} · {1}', [z.zNumber, z.registerName]) }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-list dense>
            <q-item v-for="r in zRows" :key="r[0]"><q-item-section>{{ r[0] }}</q-item-section><q-item-section side class="text-weight-medium">{{ r[1] }}</q-item-section></q-item>
          </q-list>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="reportOpen">
      <q-card style="width: 860px; max-width: 96vw" data-testid="shiftReport">
        <q-card-section class="row items-center">
          <div class="text-h6 col">{{ report.kind === 'X' ? $tr('X-звіт · зміна {0}', [report.number]) : $tr('Звіт зміни {0} · Z № {1}', [report.number, report.zReportNumber]) }}</div>
          <q-btn flat dense round icon="print" color="primary" :aria-label="$tr('Друк')" @click="printReport" />
        </q-card-section>
        <q-card-section class="q-pt-none">
          <div class="row q-col-gutter-sm q-mb-sm">
            <div v-for="t in reportTotals" :key="t[0]" class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ t[0] }}</div><div class="text-subtitle1 text-weight-medium">{{ t[1] }}</div></div>
          </div>
          <q-table :data="report.operations || []" :columns="reportColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 0 }" hide-pagination :no-data-label="$tr('Операцій немає')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="textDlg">
      <q-card style="min-width: 400px">
        <q-card-section class="text-h6">{{ textTitle }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-cash-dlg-text" v-model="textValue" dense outlined autofocus :label="textLabel" @keyup.enter="doText" /></q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn data-guide-id="finance-cash-dlg-text-save" unelevated color="primary" :label="$tr('Підтвердити')" :disable="!textValue.trim()" @click="doText" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import { formatDateTime } from '../../../utils/format';
import { escapeHtml } from '../../../services/printAgentService';

const MODES = { NONE: _tr('Без фіскалізації'), RRO: _tr('РРО'), PRRO: _tr('ПРРО') };
const RECEIPT_STATUS = { NOT_REQUIRED: _tr('Не потрібен'), PENDING: _tr('Очікує фіскалізації'), FISCALIZED: _tr('Фіскалізовано'), FAILED: _tr('Помилка') };
const METHODS = { CASH: _tr('Готівка'), CARD: _tr('Картка'), TRANSFER: _tr('Переказ'), REFUND: _tr('Повернення') };
const money = v => (v === null || v === undefined ? '—' : Number(v).toFixed(2));

export default {
  name: 'CashTab',
  mixins: [apiMixin],
  data () {
    const today = new Date().toISOString().substring(0, 10);
    return {
      registers: [], shifts: [], receipts: [], exports: [], adapters: [], receiptShift: null, receiptStatus: null, accounting: false,
      modeOptions: Object.entries(MODES).map(([value, label]) => ({ value, label })),
      receiptStatusOptions: Object.entries(RECEIPT_STATUS).map(([value, label]) => ({ value, label })),
      registerOpen: false, register: {},
      openShiftDlg: false, shiftRegister: null, openingCash: 0,
      closeDlg: false, closing: null, actualCash: '', force: false,
      zOpen: false, z: {},
      reportOpen: false, report: {},
      reportColumns: [
        { name: 'receipt', label: _tr('Квитанція'), field: 'receiptNumber', align: 'left' },
        { name: 'paidAt', label: _tr('Час'), field: r => formatDateTime(r.paidAt), align: 'left' },
        { name: 'order', label: _tr('Замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => r.patientName || '—', align: 'left' },
        { name: 'method', label: _tr('Спосіб'), field: r => [METHODS[r.method] || r.method, r.cardMask, r.terminalAuthCode].filter(Boolean).join(' · '), align: 'left' },
        { name: 'amount', label: _tr('Сума, грн'), field: r => money(r.amount), align: 'right' },
        { name: 'fiscal', label: _tr('Фіскальний №'), field: r => r.fiscalNumber || RECEIPT_STATUS[r.fiscalStatus] || '—', align: 'left' },
        { name: 'cashier', label: _tr('Касир'), field: r => r.cashierName || '—', align: 'left' }
      ],
      textDlg: false, textTitle: '', textLabel: '', textValue: '', textAction: null,
      exp: { from: today, to: today },
      regColumns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left' },
        { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'mode', label: _tr('Фіскалізація'), align: 'left' },
        { name: 'adapter', label: _tr('Адаптер'), field: 'adapterCode', align: 'left' },
        { name: 'shift', label: _tr('Зміна'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      shiftColumns: [
        { name: 'number', label: _tr('Зміна'), field: 'number', align: 'left' },
        { name: 'register', label: _tr('Каса'), field: 'registerName', align: 'left' },
        { name: 'openedAt', label: _tr('Відкрито'), field: r => formatDateTime(r.openedAt), align: 'left' },
        { name: 'closedAt', label: _tr('Закрито'), field: r => (r.closedAt ? formatDateTime(r.closedAt) : '—'), align: 'left' },
        { name: 'cash', label: _tr('Готівка, грн'), field: r => money(r.salesCash), align: 'right' },
        { name: 'card', label: _tr('Картка, грн'), field: r => money(r.salesCard), align: 'right' },
        { name: 'refunds', label: _tr('Повернення, грн'), field: r => money(r.refunds), align: 'right' },
        { name: 'unf', label: _tr('Без фіск. №'), field: 'unfiscalized', align: 'right' },
        { name: 'z', label: 'Z №', field: r => r.zReportNumber || '—', align: 'right' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      receiptColumns: [
        { name: 'receipt', label: _tr('Квитанція'), field: 'receiptNumber', align: 'left' },
        { name: 'kind', label: _tr('Тип'), field: r => (r.kind === 'REFUND' ? _tr('Повернення') : _tr('Продаж')), align: 'left' },
        { name: 'amount', label: _tr('Сума, грн'), field: r => money(r.amount), align: 'right' },
        { name: 'method', label: _tr('Спосіб'), field: 'method', align: 'left' },
        { name: 'fiscal', label: _tr('Фіскальний №'), field: r => r.fiscalNumber || '—', align: 'left' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      exportColumns: [
        { name: 'number', label: _tr('Пакет'), field: 'number', align: 'left' },
        { name: 'period', label: _tr('Період'), field: r => `${formatDateTime(r.periodFrom).substring(0, 10)} – ${formatDateTime(r.periodTo).substring(0, 10)}`, align: 'left' },
        { name: 'charges', label: _tr('Нарахувань'), field: r => _tr('{0} · {1} грн', [r.chargesCount, money(r.chargesAmount)]), align: 'right' },
        { name: 'payments', label: _tr('Оплат'), field: r => _tr('{0} · {1} грн', [r.paymentsCount, money(r.paymentsAmount)]), align: 'right' },
        { name: 'ref', label: _tr('Реф. фінмодуля'), field: r => r.externalRef || '—', align: 'left' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canEditRegister () { return getOperationAccessLevel(this.rights, 'CashRegisterEdit') > 0; },
    canCancelExport () { return getOperationAccessLevel(this.rights, 'FinanceExportCancel') > 0; },
    adapterOptions () { return this.adapters.map(a => ({ value: a.code, label: a.configured === false ? _tr('{0} — не налаштовано', [a.caption]) : a.caption, disable: a.configured === false })); },
    reportTotals () {
      const r = this.report;
      return [
        [_tr('Готівка'), money(r.salesCash)], [_tr('Картка'), money(r.salesCard)], [_tr('Переказ'), money(r.salesTransfer)], [_tr('Повернення'), money(r.refundsTotal)],
        [_tr('Знижки'), money(r.discountsTotal)], [_tr('Чистий оборот'), money(r.netTotal)], [_tr('Очікувана готівка'), money(r.expectedCash)], [_tr('Без фіскального №'), r.unfiscalized]
      ];
    },
    zRows () {
      const z = this.z;
      return [
        [_tr('Зміна'), z.shiftNumber], [_tr('Фіскалізація'), `${MODES[z.fiscalMode] || z.fiscalMode}${z.fiscalNumber ? ' · ' + z.fiscalNumber : ''}`],
        [_tr('Відкрито'), formatDateTime(z.openedAt)], [_tr('Закрито'), formatDateTime(z.closedAt)], [_tr('Готівка на початок'), money(z.openingCash)],
        [_tr('Продажі готівкою'), money(z.salesCash)], [_tr('Продажі карткою'), money(z.salesCard)], [_tr('Продажі переказом'), money(z.salesTransfer)],
        [_tr('Повернення'), money(z.refundsTotal)], [_tr('Чистий оборот'), money(z.netTotal)], [_tr('Чеків без фіскального номера'), z.unfiscalized],
        [_tr('Очікувана готівка'), money(z.expectedCash)], [_tr('Готівка за підрахунком'), money(z.actualCash)], [_tr('Розбіжність'), money(z.difference)]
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
      await Promise.allSettled([this.loadRegisters(), this.loadShifts(), this.loadReceipts(), this.loadExports(), this.loadAdapters(), this.loadIntegrations()]);
      this.loading = false;
    },
    async loadIntegrations () { try { const s = await this.$api.integrationsStatus(); this.accounting = !!(s && s.accounting && s.accounting.configured); } catch (e) { this.accounting = false; } },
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
      const ok = await this.callApi(() => this.$api.saveCashRegister(r.id, { code: r.code, name: r.name, fiscalMode: r.fiscalMode, fiscalNumber: r.fiscalNumber, adapterCode: r.adapterCode, isActive: r.isActive }), { success: _tr('Касу збережено'), loading: false });
      if (ok) { this.registerOpen = false; this.loadRegisters(); }
    },
    openShift (reg) { this.shiftRegister = reg; this.openingCash = 0; this.openShiftDlg = true; },
    async doOpenShift () {
      const ok = await this.callApi(() => this.$api.openCashShift(this.shiftRegister.id, { openingCash: Number(this.openingCash) || 0 }), { success: _tr('Зміну відкрито'), loading: false });
      if (ok) { this.openShiftDlg = false; this.loadAll(); }
    },
    openClose (shift) { this.closing = shift; this.actualCash = ''; this.force = false; this.closeDlg = true; },
    async doClose () {
      try {
        this.z = await this.$api.closeCashShift(this.closing.id, { actualCash: Number(this.actualCash), force: this.force });
        this.closeDlg = false; this.zOpen = true; this.notifyOk(_tr('Зміну закрито, Z-звіт сформовано')); this.loadAll();
      } catch (e) { this.notifyError(e); }
    },
    async showZ (shift) { const z = await this.callApi(() => this.$api.cashZReport(shift.id), { loading: false }); if (z) { this.z = z; this.zOpen = true; } },
    async showReport (shift) { const r = await this.callApi(() => this.$api.cashShiftReport(shift.id), { loading: false }); if (r) { this.report = r; this.reportOpen = true; } },
    printReport () {
      const r = this.report;
      const w = window.open('', '_blank', 'width=900,height=900');
      if (!w) return;
      const rows = (r.operations || []).map(o => `<tr>${this.reportColumns.map(c => `<td>${escapeHtml(typeof c.field === 'function' ? c.field(o) : o[c.field])}</td>`).join('')}</tr>`).join('');
      const totals = this.reportTotals.map(t => `<td><small>${escapeHtml(t[0])}</small><br><b>${escapeHtml(t[1])}</b></td>`).join('');
      const title = r.kind === 'X' ? _tr('X-звіт · зміна {0}', [r.number]) : _tr('Звіт зміни {0} · Z № {1}', [r.number, r.zReportNumber]);
      w.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>${escapeHtml(title)}</title><style>body{font-family:Arial,sans-serif;font-size:12px;margin:12mm}table{border-collapse:collapse;width:100%;margin-top:8px}td,th{border:1px solid #999;padding:4px;text-align:left}</style></head><body>
        <h3>${escapeHtml(title)}</h3><div>${escapeHtml(r.registerName)} · ${escapeHtml(formatDateTime(r.openedAt))}${r.closedAt ? ' – ' + escapeHtml(formatDateTime(r.closedAt)) : ''}</div>
        <table><tr>${totals}</tr></table>
        <table><tr>${this.reportColumns.map(c => `<th>${escapeHtml(c.label)}</th>`).join('')}</tr>${rows}</table>
        <script>window.onload=function(){window.print();}<\/script></body></html>`);
      w.document.close();
    },
    ask (title, label, action) { this.textTitle = title; this.textLabel = label; this.textValue = ''; this.textAction = action; this.textDlg = true; },
    askNumber (row) { this.ask(_tr('Фіскальний номер чека'), _tr('Фіскальний номер з пристрою *'), async v => { await this.$api.confirmFiscalReceipt(row.id, v); }); },
    askFail (row) { this.ask(_tr('Помилка фіскалізації'), _tr('Причина *'), async v => { await this.$api.failFiscalReceipt(row.id, v); }); },
    async doText () {
      try { await this.textAction(this.textValue.trim()); this.textDlg = false; this.notifyOk(_tr('Збережено')); this.loadAll(); } catch (e) { this.notifyError(e); }
    },
    async retry (row) { await this.callApi(() => this.$api.retryFiscalReceipt(row.id), { success: _tr('Повторну спробу виконано'), loading: false }); this.loadAll(); },
    async createExport () {
      const ok = await this.callApi(() => this.$api.createFinanceExport({ from: this.exp.from, to: this.exp.to }), { success: _tr('Пакет передачі сформовано'), loading: false });
      if (ok) this.loadExports();
    },
    async exportAction (row, action) {
      const labels = { sent: _tr('Пакет позначено відправленим'), confirm: _tr('Прийняття підтверджено'), cancel: _tr('Пакет скасовано, дані повернуто в чергу'), send: _tr('Пакет надіслано в бухгалтерію'), sync: _tr('Стан пакета оновлено') };
      await this.callApi(() => this.$api.financeExportAction(row.id, action), { success: labels[action], loading: false });
      this.loadExports();
    }
  }
};
</script>
