<template>
  <div data-testid="preauthTab">
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-3"><q-select data-guide-id="finance-preauth-f-status" v-model="statusFilter" :options="statusOptions" emit-value map-options clearable dense outlined label="Стан" @input="load" /></div>
      <div class="col text-caption text-grey-7">Запит гарантійного листа → очікування → «погоджено» (з переліком послуг) або «відмовлено». Погоджений лист застосовується до замовлення того самого пацієнта.</div>
      <div class="col-auto"><q-btn data-guide-id="finance-preauth-add" unelevated dense color="primary" icon="add" label="Новий запит" data-testid="preauthAdd" @click="openCreate" /></div>
    </div>

    <div class="medlink-card">
      <q-table data-guide-id="finance-preauth-table" :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" no-data-label="Запитів на погодження ще немає" data-testid="preauthTable">
        <template v-slot:body-cell-status="props">
          <q-td :props="props"><q-chip data-guide-id="finance-preauth-status" dense square :color="statusColor(props.row)">{{ statusLabel(props.row) }}</q-chip></q-td>
        </template>
        <template v-slot:body-cell-items="props">
          <q-td :props="props"><span v-for="i in props.row.items" :key="i.id" class="q-mr-xs"><q-badge :color="props.row.status === 'APPROVED' ? (i.isApproved ? 'green-7' : 'grey-5') : 'blue-grey-4'" :label="i.code" /></span></q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn data-guide-id="finance-preauth-approve" v-if="props.row.status === 'REQUESTED'" flat dense round size="sm" icon="check_circle" color="green-8" aria-label="Погоджено" @click="openApprove(props.row)"><q-tooltip>Внести відповідь «погоджено»</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-preauth-reject" v-if="props.row.status === 'REQUESTED'" flat dense round size="sm" icon="cancel" color="negative" aria-label="Відмовлено" @click="askReason(props.row, 'reject')"><q-tooltip>Внести відповідь «відмовлено»</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-preauth-apply" v-if="props.row.status === 'APPROVED' && !props.row.isExpired" flat dense round size="sm" icon="assignment_turned_in" color="primary" aria-label="Застосувати до замовлення" @click="openApply(props.row)"><q-tooltip>Застосувати до замовлення</q-tooltip></q-btn>
            <q-btn data-guide-id="finance-preauth-cancel" v-if="['REQUESTED', 'APPROVED'].includes(props.row.status)" flat dense round size="sm" icon="block" color="grey-8" aria-label="Скасувати запит" @click="askReason(props.row, 'cancel')"><q-tooltip>Скасувати запит</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="createOpen">
      <q-card style="min-width: 520px">
        <q-card-section class="text-h6">Запит на погодження страхової</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="finance-preauth-dlg-payer" v-model="form.payer" :options="payerOptions" option-value="id" option-label="label" emit-value map-options dense outlined label="Страхова програма / платник *" />
          <q-select data-guide-id="finance-preauth-dlg-patient" v-model="form.patient" :options="patientOptions" option-label="label" use-input input-debounce="300" dense outlined label="Пацієнт *" @filter="searchPatients" />
          <q-select data-guide-id="finance-preauth-dlg-tests" v-model="form.tests" :options="testOptions" option-label="label" multiple use-chips use-input input-debounce="300" dense outlined label="Послуги для погодження *" @filter="searchTests" />
          <q-input v-model="form.note" dense outlined label="Примітка" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-preauth-dlg-save" unelevated color="primary" label="Створити запит" :disable="!form.payer || !form.patient || !form.tests.length" data-testid="preauthSave" @click="create" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="approveOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">Відповідь страхової: погоджено</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input data-guide-id="finance-preauth-dlg-letter" v-model="approve.authorizationNumber" dense outlined label="Номер гарантійного листа *" data-testid="preauthLetter" />
          <q-input data-guide-id="finance-preauth-dlg-valid" v-model="approve.validTo" dense outlined type="date" label="Діє до" />
          <div class="text-caption text-grey-8">Погоджені послуги:</div>
          <q-option-group data-guide-id="finance-preauth-dlg-items" v-model="approve.testIds" type="checkbox" :options="approveItems" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-preauth-dlg-approve-save" unelevated color="positive" label="Зберегти" :disable="!approve.authorizationNumber || !approve.testIds.length" data-testid="preauthApproveSave" @click="doApprove" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="applyOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">Застосувати погодження до замовлення</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="finance-preauth-dlg-order" v-model="apply.orderId" :options="orderOptions" option-value="id" option-label="label" emit-value map-options dense outlined label="Замовлення пацієнта *" />
          <q-checkbox data-guide-id="finance-preauth-dlg-partial" v-model="apply.allowPartial" label="Дозволити часткове застосування (послуги поза погодженими оплатить пацієнт)" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-preauth-dlg-apply-save" unelevated color="primary" label="Застосувати" :disable="!apply.orderId" @click="doApply" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="reasonOpen">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ reasonKind === 'reject' ? 'Причина відмови страхової' : 'Причина скасування запиту' }}</q-card-section>
        <q-card-section><q-input data-guide-id="finance-preauth-dlg-reason" v-model="reason" dense outlined autofocus label="Причина *" @keyup.enter="doReason" /></q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-preauth-dlg-reason-save" unelevated color="primary" label="Підтвердити" :disable="!reason.trim()" @click="doReason" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDate, formatDateTime } from '../../../utils/format';

const STATUSES = { REQUESTED: 'Очікує відповіді', APPROVED: 'Погоджено', REJECTED: 'Відмовлено', CANCELLED: 'Скасовано' };

export default {
  name: 'PreauthTab',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], statusFilter: null, payers: [],
      statusOptions: Object.entries(STATUSES).map(([value, label]) => ({ value, label })),
      createOpen: false, form: { payer: null, patient: null, tests: [], note: '' }, patientOptions: [], testOptions: [],
      approveOpen: false, approve: { id: null, authorizationNumber: '', validTo: '', testIds: [] }, approveItems: [],
      applyOpen: false, apply: { id: null, orderId: null, allowPartial: false }, orderOptions: [],
      reasonOpen: false, reasonKind: 'reject', reason: '', current: null,
      columns: [
        { name: 'number', label: '№', field: 'number', align: 'left', sortable: true },
        { name: 'payer', label: 'Програма', field: 'payerName', align: 'left' },
        { name: 'patient', label: 'Пацієнт', field: 'patientName', align: 'left' },
        { name: 'items', label: 'Послуги', align: 'left' },
        { name: 'amount', label: 'Сума, грн', field: r => (r.status === 'APPROVED' ? r.approvedAmount : r.requestedAmount).toFixed(2), align: 'right' },
        { name: 'letter', label: 'Лист №', field: r => r.authorizationNumber || '—', align: 'left' },
        { name: 'validTo', label: 'Діє до', field: r => (r.validTo ? formatDate(r.validTo) : '—'), align: 'left' },
        { name: 'requestedAt', label: 'Запит', field: r => formatDateTime(r.requestedAt), align: 'left' },
        { name: 'status', label: 'Стан', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    payerOptions () { return this.payers.filter(p => p.kind !== 'PATIENT' && p.isActive !== false).map(p => ({ id: p.id, label: `${p.name}${p.organizationName ? ' · ' + p.organizationName : ''}` })); }
  },
  created () { this.load(); this.loadPayers(); },
  methods: {
    statusLabel (r) { return r.isExpired ? 'Строк минув' : STATUSES[r.status] || r.status; },
    statusColor (r) { return r.isExpired ? 'orange-2' : ({ REQUESTED: 'amber-2', APPROVED: 'green-2', REJECTED: 'red-2', CANCELLED: 'blue-grey-1' })[r.status] || 'grey-3'; },
    async load () { const res = await this.callApi(() => this.$api.preauths({ status: this.statusFilter })); if (res !== undefined) this.rows = this.asList(res); },
    async loadPayers () { try { this.payers = this.asList(await this.$api.payers()); } catch (e) { this.payers = []; } },
    async searchPatients (val, update) {
      if (!val || val.length < 2) { update(() => {}); return; }
      try {
        const list = this.asList(await this.$api.searchPatients(val));
        update(() => { this.patientOptions = list.map(p => ({ id: p.id, label: `${p.fullName || p.caption || p.name} · ${p.birthDate ? formatDate(p.birthDate) : '—'}` })); });
      } catch (e) { update(() => { this.patientOptions = []; }); }
    },
    async searchTests (val, update) {
      if (!val || val.length < 2) { update(() => {}); return; }
      try {
        const list = this.asList(await this.$api.dictList('tests', { search: val, pageSize: 30 }));
        update(() => { this.testOptions = list.map(t => ({ id: t.id, label: `${t.code} · ${t.name}` })); });
      } catch (e) { update(() => { this.testOptions = []; }); }
    },
    openCreate () { this.form = { payer: null, patient: null, tests: [], note: '' }; this.createOpen = true; },
    async create () {
      const f = this.form;
      const ok = await this.callApi(() => this.$api.createPreauth({ payerId: f.payer, patientId: f.patient.id, testIds: f.tests.map(t => t.id), note: f.note }), { success: 'Запит створено — очікуємо відповіді страхової', loading: false });
      if (ok) { this.createOpen = false; this.load(); }
    },
    openApprove (row) {
      this.approve = { id: row.id, authorizationNumber: '', validTo: '', testIds: row.items.map(i => i.testId) };
      this.approveItems = row.items.map(i => ({ value: i.testId, label: `${i.code} · ${i.name} — ${i.amount.toFixed(2)} грн` }));
      this.approveOpen = true;
    },
    async doApprove () {
      const a = this.approve;
      const ok = await this.callApi(() => this.$api.approvePreauth(a.id, { authorizationNumber: a.authorizationNumber.trim(), validTo: a.validTo || null, approvedTestIds: a.testIds }), { success: 'Погодження збережено', loading: false });
      if (ok) { this.approveOpen = false; this.load(); }
    },
    askReason (row, kind) { this.current = row; this.reasonKind = kind; this.reason = ''; this.reasonOpen = true; },
    async doReason () {
      const call = this.reasonKind === 'reject' ? this.$api.rejectPreauth : this.$api.cancelPreauth;
      const ok = await this.callApi(() => call(this.current.id, this.reason.trim()), { success: this.reasonKind === 'reject' ? 'Відмову страхової збережено' : 'Запит скасовано', loading: false });
      if (ok) { this.reasonOpen = false; this.load(); }
    },
    async openApply (row) {
      this.apply = { id: row.id, orderId: null, allowPartial: false };
      const res = await this.callApi(() => this.$api.getOrders({ patientId: row.patientId, pageSize: 30 }), { loading: false });
      this.orderOptions = this.asList(res).filter(o => o.status !== 'CANCELLED').map(o => ({ id: o.id, label: `${o.orderNumber} · ${formatDate(o.orderDatetime || o.createdAt)}` }));
      this.applyOpen = true;
    },
    async doApply () {
      const a = this.apply;
      try {
        const res = await this.$api.applyPreauth(a.id, { orderId: a.orderId, allowPartial: a.allowPartial });
        this.notifyOk(res.uncovered && res.uncovered.length ? `Застосовано. Не входять до погоджених (оплатить пацієнт): ${res.uncovered.join(', ')}` : 'Погодження застосовано до замовлення');
        this.applyOpen = false; this.load();
      } catch (e) { this.notifyError(e); }
    }
  }
};
</script>
