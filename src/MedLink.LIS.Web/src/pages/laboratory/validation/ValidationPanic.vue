<template>
  <div class="validation-page" data-testid="validationPage">
    <page-header :title="$tr('Валідація та критичні значення')" icon="fas fa-user-check" :subtitle="$tr('Робоче місце лікаря-лаборанта: верифікація результатів, порівняння з попередніми, критичні значення та сповіщення лікаря')" :breadcrumbs="[{ label: $tr('Валідація') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <sop-button screen="validation" :test-code="active ? active.testCode : null" />
      <span class="inline-block">
        <q-btn unelevated dense color="green-8" icon="done_all" :label="$tr('Верифікувати обрані ({0})', [selected.length])" :disable="!selected.length || !canVerify" data-testid="verifySelected" @click="verifySelected" />
        <q-tooltip v-if="!canVerify">{{ verifyHint }}</q-tooltip>
      </span>
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary">
      <q-tab name="review" icon="rate_review" :label="$tr('На верифікацію ({0})', [rows.length])" data-testid="tab-review" />
      <q-tab name="pending" icon="priority_high" :label="$tr('Критичні без сповіщення ({0})', [pending.length])" data-testid="tab-panic" />
      <q-tab name="calls" icon="call" :label="$tr('Журнал сповіщень ({0})', [calls.length])" data-testid="tab-calls" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <!-- На верифікацію -->
      <q-tab-panel name="review" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-3"><q-input data-guide-id="validation-f-search" v-model="filters.search" dense outlined clearable :placeholder="$tr('Пацієнт / тест / штрихкод')" @keyup.enter="load" @clear="load"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
          <div class="col-6 col-md-2"><q-select data-guide-id="validation-f-status" v-model="filters.status" dense outlined :label="$tr('Статус')" :options="[{ value: 'NEEDS_REVIEW,RESULTED', label: $tr('Очікує лікаря + з результатом') }, { value: 'NEEDS_REVIEW', label: $tr('Тільки очікує лікаря') }, { value: 'RESULTED', label: $tr('Тільки з результатом') }]" emit-value map-options @input="load" /></div>
          <div class="col-6 col-md-2"><q-select data-guide-id="validation-f-flag" v-model="filters.flag" dense outlined clearable :label="$tr('Прапорець')" :options="flagOptions" emit-value map-options @input="load" /></div>
          <div class="col-6 col-md-2"><q-toggle data-guide-id="validation-f-cito" v-model="filters.cito" label="CITO" color="deep-orange-6" keep-color @input="load" /></div>
          <div data-testid="validationRulesHint" class="col-6 col-md-3 text-right text-caption text-grey-7">{{ $tr('Критичні значення — з коментарем лікаря') }}</div>
        </div>
        <div class="medlink-card">
          <q-table :data="rows" :columns="columns" row-key="orderTestId" dense flat :loading="loading" :selected.sync="selected" selection="multiple" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]" :no-data-label="$tr('Результатів на верифікацію немає')" data-testid="reviewTable">
            <template v-slot:body="props">
              <q-tr data-guide-id="validation-row" :props="props" :class="{ 'bg-red-1': isCritical(props.row.flag), 'row-status--cito': props.row.isCito }" class="cursor-pointer" @click="active = props.row" @dblclick="openVerify(props.row)">
                <q-td auto-width><q-checkbox data-guide-id="validation-row-check" v-model="props.selected" dense /></q-td>
                <q-td key="patient" :props="props"><div>{{ props.row.patientName }}</div><div class="text-caption text-grey-7">{{ props.row.patientAgeGender }} · {{ props.row.orderNumber }}</div></q-td>
                <q-td key="test" :props="props"><b>{{ props.row.testName || props.row.testCode }}</b><q-tooltip v-if="props.row.testName">{{ props.row.testCode }}</q-tooltip></q-td>
                <q-td key="value" :props="props" class="text-right"><span :class="flagCss(props.row.flag)" class="text-weight-bold">{{ display(props.row.value) }}</span> <span class="text-caption text-grey-7">{{ props.row.unit | unit }}</span><corrected-badge v-if="props.row.resultSource === 'CORRECTED'" :instrument-value="props.row.instrumentValue" /></q-td>
                <q-td key="reference" :props="props">{{ referenceDisplay(props.row) || '—' }}</q-td>
                <q-td key="flag" :props="props" class="text-center"><flag-marker :flag="props.row.flag || 'NONE'" /></q-td>
                <q-td key="previous" :props="props" class="text-right">
                  <span v-if="props.row.previousValue !== null && props.row.previousValue !== undefined">{{ props.row.previousValue | num }} <span class="text-caption text-grey-6">{{ props.row.previousAt | date }}</span></span>
                  <span v-else class="text-grey-5">—</span>
                </q-td>
                <q-td key="delta" :props="props" class="text-right"><span :class="props.row.deltaAlert ? 'text-orange-9 text-weight-bold' : ''">{{ props.row.deltaPercent | pct }}</span></q-td>
                <q-td key="status" :props="props"><status-chip :value="props.row.status" type="test" /><q-badge v-if="props.row.isLockedOut" color="purple-6" class="q-ml-xs"><q-icon name="lock" size="10px" /></q-badge></q-td>
                <q-td key="actions" :props="props" class="text-right no-wrap" @click.stop>
                  <span class="inline-block">
                    <q-btn data-guide-id="validation-verify-btn" flat dense round size="sm" icon="how_to_reg" color="green-8" :disable="!canVerify" :data-testid="`verify-${props.row.testCode}`" @click="openVerify(props.row)" />
                    <q-tooltip>{{ canVerify ? $tr('Верифікувати') : verifyHint }}</q-tooltip>
                  </span>
                  <span v-if="isCritical(props.row.flag)" class="inline-block">
                    <q-btn flat dense round size="sm" icon="call" color="negative" :disable="!canCall" @click="openCall(props.row)" />
                    <q-tooltip>{{ canCall ? $tr('Записати сповіщення') : rightHint }}</q-tooltip>
                  </span>
                  <span class="inline-block">
                    <q-btn data-guide-id="validation-ico-edit" flat dense round size="sm" icon="edit_note" color="primary" :disable="!!editReason(props.row)" :data-testid="`edit-${props.row.testCode}`" @click="openEditor(props.row)" />
                    <q-tooltip>{{ editReason(props.row) || $tr('Коригувати результат') }}</q-tooltip>
                  </span>
                  <span class="inline-block">
                    <q-btn data-guide-id="validation-ico-replay" flat dense round size="sm" icon="replay" color="purple-6" :disable="!canRerun" :data-testid="`rerun-${props.row.testCode}`" @click="rerun(props.row)" />
                    <q-tooltip>{{ canRerun ? $tr('Повтор') : rightHint }}</q-tooltip>
                  </span>
                  <span class="inline-block">
                    <q-btn data-guide-id="validation-ico-block" flat dense round size="sm" icon="block" color="negative" :disable="!canReject" :data-testid="`reject-${props.row.testCode}`" @click="askReject(props.row)" />
                    <q-tooltip>{{ canReject ? $tr('Відхилити') : rightHint }}</q-tooltip>
                  </span>
                  <q-btn flat dense round size="sm" icon="open_in_new" color="grey-8" :disable="!props.row.orderId" @click="$router.push({ name: 'lab-order-card', params: { id: props.row.orderId } })"><q-tooltip>{{ $tr('Замовлення') }}</q-tooltip></q-btn>
                </q-td>
              </q-tr>
            </template>
          </q-table>
        </div>

        <!-- Порівняння з попереднім -->
        <div v-if="active" class="medlink-card q-mt-sm q-pa-md" data-testid="comparePanel">
          <div class="row q-col-gutter-md items-center">
            <div class="col-12 col-md-3">
              <div class="text-caption text-grey-7">{{ $tr('Пацієнт') }}</div>
              <div class="text-weight-bold">{{ active.patientName }}</div>
              <div class="text-caption">{{ active.patientAgeGender }}</div>
            </div>
            <div class="col-6 col-md-2 text-center">
              <div class="text-caption text-grey-7">{{ $tr('Попередній верифікований') }}</div>
              <div class="text-h6 text-grey-8">{{ active.previousValue !== null && active.previousValue !== undefined ? formatNumber(active.previousValue) : '—' }}</div>
              <div class="text-caption">{{ active.previousAt | datetime }}</div>
            </div>
            <div class="col-6 col-md-1 text-center"><q-icon :name="deltaIcon(active)" size="28px" :color="active.deltaAlert ? 'orange-9' : 'grey-6'" /><div class="text-caption">{{ active.deltaPercent | pct }}</div></div>
            <div class="col-6 col-md-2 text-center">
              <div class="text-caption text-grey-7">{{ $tr('Поточний') }}</div>
              <div class="text-h5" :class="flagCss(active.flag)">{{ display(active.value) }}</div>
              <div class="text-caption">{{ $tr('{0} · норма {1}', [unitText(active.unit), referenceDisplay(active)]) }}</div>
            </div>
            <div class="col-12 col-md-4">
              <trend-mini :points="trend" :low="active.normLow" :high="active.normHigh" />
              <div class="text-caption text-grey-6 text-center">{{ $tr('динаміка показника') }}</div>
            </div>
          </div>
        </div>
      </q-tab-panel>

      <!-- Критичні без сповіщення -->
      <q-tab-panel name="pending" class="q-pa-none">
        <div data-guide-id="validation-alert-info" class="medlink-card q-pa-sm q-mb-sm text-caption row items-center q-gutter-sm" data-testid="criticalAlertInfo">
          <q-icon :name="alertsEnabled ? 'notifications_active' : 'notifications_off'" :color="alertsEnabled ? 'negative' : 'grey-6'" size="18px" />
          <span v-if="alertsEnabled">{{ $tr('Лікарю-направнику автоматично надсилається сповіщення; якщо сповіщення не записано за {0} хв — ескалація завідувачу КДЛ.', [escalationMinutes]) }}</span>
          <span v-else class="text-grey-7">{{ $tr('Автоматичні сповіщення лікарю про критичне вимкнено в налаштуваннях клініки — лише повідомлення лікарю і запис у журналі.') }}</span>
        </div>
        <div class="medlink-card">
          <q-table :data="pending" :columns="pendingColumns" row-key="resultId" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Усі критичні результати опрацьовано')" data-testid="panicTable">
            <template v-slot:body-cell-value="props"><q-td :props="props"><span class="val-critical">{{ props.row.value | num }} {{ props.row.unit | unit }}</span></q-td></template>
            <template v-slot:body-cell-alert="props">
              <q-td :props="props">
                <template v-if="alertOf(props.row)">
                  <q-chip data-guide-id="validation-alert-status" dense square :color="alertOf(props.row).status === 'ESCALATED' ? 'red-2' : 'orange-1'" :text-color="alertOf(props.row).status === 'ESCALATED' ? 'red-10' : 'orange-10'" :icon="alertOf(props.row).status === 'ESCALATED' ? 'campaign' : 'schedule'" :data-testid="`alert-${props.row.testCode}`">
                    {{ alertText(alertOf(props.row)) }}
                  </q-chip>
                  <q-tooltip max-width="360px">{{ alertTooltip(alertOf(props.row)) }}</q-tooltip>
                </template>
                <span v-else class="text-grey-5">—</span>
              </q-td>
            </template>
            <template v-slot:body-cell-flag="props"><q-td :props="props"><flag-marker :flag="props.row.flag" show-label /></q-td></template>
            <template v-slot:body-cell-enteredAt="props"><q-td :props="props">{{ props.row.enteredAt || props.row.resultedAt | datetime }}</q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <duty-call-button :result-id="props.row.resultId" :order-id="props.row.orderId" :disable="!canCall" testid="quickCall" />
                <q-btn data-guide-id="validation-call-btn" dense color="negative" icon="call" :label="$tr('Сповіщення')" size="sm" :disable="!canCall" :data-testid="`call-${props.row.testCode}`" @click="openCall(props.row)"><q-tooltip v-if="!canCall">{{ rightHint }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="open_in_new" color="grey-8" :disable="!props.row.orderId" @click="$router.push({ name: 'lab-order-card', params: { id: props.row.orderId } })" />
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Журнал сповіщень -->
      <q-tab-panel name="calls" class="q-pa-none">
        <div class="medlink-card">
          <q-table :data="calls" :columns="callColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25, sortBy: 'notifiedAt', descending: true }" :no-data-label="$tr('Сповіщень ще не записано')" data-testid="callsTable">
            <template v-slot:body-cell-notifiedAt="props"><q-td :props="props">{{ props.row.notifiedAt | datetime }}</q-td></template>
            <template v-slot:body-cell-readback="props"><q-td :props="props"><q-icon :name="props.row.readbackConfirmed ? 'check_circle' : 'cancel'" :color="props.row.readbackConfirmed ? 'positive' : 'negative'" /></q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn flat dense round size="sm" icon="edit" color="primary" :disable="!canEditCall" @click="editCall(props.row)"><q-tooltip>{{ canEditCall ? $tr('Змінити запис') : rightHint }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="delete" color="grey-7" :disable="!canDeleteCall" @click="askDeleteCall(props.row)"><q-tooltip>{{ canDeleteCall ? $tr('Видалити запис') : rightHint }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <verify-result-dialog v-model="verifyOpen" :row="activeRow" @verified="afterVerify" />
    <rerun-dialog v-model="rerunOpen" :row="activeRow" @done="afterRerun" @failed="notifyError" />
    <result-editor-dialog v-model="editorOpen" :row="activeRow" @saved="load" />
    <panic-call-dialog v-model="callOpen" :result="activeRow" :call="activeCall" @saved="load" />
    <confirm-dialog v-model="rejectOpen" :title="$tr('Відхилити результат')" :message="$tr('Результат {0} буде відхилено.', [activeRow.testCode])" :ok-label="$tr('Відхилити')" color="negative" icon="block" with-reason reason-required :reason-options="rejectionReasonNames" @confirm="doReject" />
    <confirm-dialog v-model="deleteCallOpen" :title="$tr('Видалити запис сповіщення')" :message="$tr('Запис буде видалено з журналу (з аудитом).')" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDeleteCall" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import reasonsMixin from '../../../mixins/reasonsMixin';
import VerifyResultDialog from '../../../components/results/VerifyResultDialog.vue';
import ResultEditorDialog from '../../../components/results/ResultEditorDialog.vue';
import PanicCallDialog from './PanicCallDialog.vue';
import DutyCallButton from '../../../components/results/DutyCallButton.vue';
import TrendMini from '../../../components/charts/TrendMini.vue';
import SopButton from '../../../components/quality/SopButton.vue';
import { FLAG, toOptions, isCritical, flagMeta } from '../../../utils/statuses';
import { verifyGroup } from '../../../services/resultReason';
import CorrectedBadge from '../../../components/results/CorrectedBadge.vue';
import { referenceDisplay, formatNumber, formatDateTime, formatUnit } from '../../../utils/format';
import { canVerify as verifyAllowed, allows, enterBlockReason, resultRulesContext, CALL_OPERATION, CALL_EDIT_OPERATION, CALL_DELETE_OPERATION, RERUN_OPERATION, REJECT_OPERATION, VERIFY_HINT, RIGHT_HINT } from '../../../utils/resultRules';

export default {
  name: 'ValidationPanic',
  mixins: [apiMixin, reasonsMixin],
  components: { VerifyResultDialog, ResultEditorDialog, PanicCallDialog, DutyCallButton, TrendMini, SopButton, CorrectedBadge },
  data () {
    return {
      tab: 'review',
      rows: [], pending: [], calls: [], trend: [],
      selected: [],
      active: null, activeRow: {}, activeCall: null,
      filters: { search: '', status: 'NEEDS_REVIEW,RESULTED', flag: null, cito: false },
      flagOptions: toOptions(FLAG),
      pagination: { rowsPerPage: 25 },
      verifyOpen: false, editorOpen: false, rerunOpen: false, callOpen: false, rejectOpen: false, deleteCallOpen: false,
      columns: [
        { name: 'patient', label: _tr('Пацієнт'), align: 'left' },
        { name: 'test', label: _tr('Тест'), align: 'left' },
        { name: 'value', label: _tr('Результат'), align: 'right' },
        { name: 'reference', label: _tr('Норма'), align: 'left' },
        { name: 'flag', label: _tr('Прапорець'), align: 'center' },
        { name: 'previous', label: _tr('Попередній верифікований'), align: 'right' },
        { name: 'delta', label: 'Δ%', align: 'right' },
        { name: 'status', label: _tr('Статус'), align: 'left' },
        { name: 'actions', label: _tr('Дії'), align: 'right' }
      ],
      pendingColumns: [
        { name: 'patientName', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'orderNumber', label: _tr('№ замовл.'), field: 'orderNumber', align: 'left' },
        { name: 'test', label: _tr('Тест'), field: r => r.testName || r.testCode, align: 'left' },
        { name: 'value', label: _tr('Значення'), field: 'value', align: 'right' },
        { name: 'flag', label: _tr('Прапорець'), field: 'flag', align: 'left' },
        { name: 'enteredAt', label: _tr('Коли'), align: 'left' },
        { name: 'alert', label: _tr('Сповіщення лікарю'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      alerts: [], alertsEnabled: false, escalationMinutes: 30,
      callColumns: [
        { name: 'notifiedAt', label: _tr('Коли'), field: 'notifiedAt', align: 'left', sortable: true },
        { name: 'patientName', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'testCode', label: _tr('Тест'), field: r => this.testNameOf(r.testCode), align: 'left' },
        { name: 'value', label: _tr('Значення'), field: 'value', align: 'right' },
        { name: 'doctor', label: _tr('Лікар'), field: r => r.doctorNotifiedName || r.doctorName, align: 'left' },
        { name: 'phone', label: _tr('Телефон'), field: 'phone', align: 'left' },
        { name: 'department', label: _tr('Відділення'), field: 'department', align: 'left' },
        { name: 'readback', label: 'Read-back', align: 'center' },
        { name: 'by', label: _tr('Повідомив'), field: r => r.notifiedByName || r.notifiedById, align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    rules () { return resultRulesContext(this.$store); },
    canVerify () { return verifyAllowed(this.rules.rights, this.rules.roles, this.rules.clinic); },
    canCall () { return allows(this.rules.rights, CALL_OPERATION); },
    canEditCall () { return allows(this.rules.rights, CALL_EDIT_OPERATION); },
    canDeleteCall () { return allows(this.rules.rights, CALL_DELETE_OPERATION); },
    canRerun () { return allows(this.rules.rights, RERUN_OPERATION); },
    canReject () { return allows(this.rules.rights, REJECT_OPERATION); },
    verifyHint () { return VERIFY_HINT; },
    rightHint () { return RIGHT_HINT; }
  },
  watch: {
    active (row) { this.loadTrend(row); },
    tab (t) { this.$router.replace({ query: { ...this.$route.query, tab: t === 'pending' ? 'panic' : t } }).catch(() => {}); }
  },
  created () {
    if (this.$route.query.tab === 'panic' || this.$route.query.tab === 'pending') this.tab = 'pending';
    else if (this.$route.query.tab === 'calls') this.tab = 'calls';
    this.$store.dispatch('dictionaries/loadMany', ['tests']);
    this.load();
  },
  methods: {
    testNameOf (code) { const t = (this.$store.getters['dictionaries/items']('tests') || []).find(x => x.code === code); return t && t.name ? t.name : code; },
    unitText (u) { return formatUnit(u); },
    isCritical, referenceDisplay, formatNumber, formatDateTime,
    editReason (row) { return enterBlockReason(row, this.rules.rights); },
    flagCss (f) { return flagMeta(f || 'NONE').css; },
    display (v) { return v === null || v === undefined || v === '' ? '—' : (isNaN(Number(v)) ? v : formatNumber(v)); },
    deltaIcon (r) { const d = Number(r.deltaPercent); if (!d) return 'trending_flat'; return d > 0 ? 'trending_up' : 'trending_down'; },
    async load () {
      this.loading = true;
      const results = await Promise.allSettled([
        this.$api.getWorklist({ status: this.filters.status, flag: this.filters.flag, cito: this.filters.cito ? true : null, search: this.filters.search, pageSize: 500 }),
        this.$api.panicPending(),
        this.$api.getPanicCalls({ pageSize: 200 })
      ]);
      if (results[0].status === 'fulfilled') this.rows = this.asList(results[0].value);
      if (results[1].status === 'fulfilled') this.pending = this.asList(results[1].value);
      if (results[2].status === 'fulfilled') this.calls = this.asList(results[2].value);
      this.loadAlerts();
      const failed = results.find(r => r.status === 'rejected');
      this.apiError = failed && !this.apiOffline ? failed.reason.userMessage : null;
      this.loading = false;
      if (this.$route.query.resultId && this.pending.length) {
        const r = this.pending.find(p => p.resultId === this.$route.query.resultId);
        if (r) this.openCall(r);
      }
      this.$store.dispatch('laboratory/refreshStatus');
    },
    async loadAlerts () {
      try {
        const res = await this.$api.criticalAlerts({ status: 'OPEN,ESCALATED' });
        this.alerts = (res && res.items) || []; this.alertsEnabled = !!(res && res.enabled); this.escalationMinutes = (res && res.escalationMinutes) || 30;
      } catch (e) { this.alerts = []; }
    },
    alertOf (row) { return this.alerts.find(a => a.resultId === row.resultId || a.orderTestId === row.orderTestId) || null; },
    alertText (a) {
      if (a.status === 'ESCALATED') return _tr('Ескальовано завідувачу');
      const m = a.minutesToEscalation;
      return m === null || m === undefined ? _tr('Лікаря сповіщено') : (m > 0 ? _tr('Ескалація через {0} хв', [m]) : _tr('Ескалація зараз'));
    },
    alertTooltip (a) {
      const parts = [];
      parts.push(a.doctorNotifiedAt ? _tr('Лікарю {0} надіслано ({1}) {2}', [a.doctorName || '', a.doctorChannels, formatDateTime(a.doctorNotifiedAt)]) : (a.note || _tr('Сповіщення лікарю не надіслано')));
      if (a.escalatedAt) parts.push(_tr('Ескалація {0}{1}', [formatDateTime(a.escalatedAt), a.escalatedTo && a.escalatedTo.length ? ': ' + a.escalatedTo.join(', ') : '']));
      parts.push(_tr('Запишіть сповіщення лікарю — очікування закриється.'));
      return parts.join('. ');
    },
    async loadTrend (row) {
      this.trend = [];
      if (!row || !row.patientId) return;
      try { this.trend = this.asList(await this.$api.patientTrend(row.patientId, row.testCode)); } catch (e) { this.trend = []; }
    },
    openVerify (row) {
      if (!this.canVerify) { this.$q.notify({ type: 'warning', message: this.verifyHint }); return; }
      this.activeRow = row; this.verifyOpen = true;
    },
    openEditor (row) { this.activeRow = row; this.editorOpen = true; },
    openCall (row) { this.activeRow = row; this.activeCall = null; this.callOpen = true; },
    editCall (call) { this.activeCall = call; this.activeRow = { patientName: call.patientName, testCode: call.testCode, value: call.value, orderNumber: '' }; this.callOpen = true; },
    askDeleteCall (call) { this.activeCall = call; this.deleteCallOpen = true; },
    async doDeleteCall () { try { await this.$api.deletePanicCall(this.activeCall.id); this.notifyOk(_tr('Запис видалено')); this.load(); } catch (e) { this.notifyError(e); } },
    async afterVerify () {
      await this.load();
      if (isCritical(this.activeRow.flag)) {
        const stillPending = this.pending.find(p => p.resultId === this.activeRow.resultId || p.orderTestId === this.activeRow.orderTestId);
        if (stillPending) { this.$q.notify({ type: 'warning', message: _tr('Критичне значення верифіковано — запишіть сповіщення лікарю'), timeout: 6000 }); this.openCall(stillPending); }
      }
    },
    async verifySelected () {
      if (!this.canVerify) { this.$q.notify({ type: 'warning', message: this.verifyHint }); return; }
      const crit = this.selected.filter(r => isCritical(r.flag));
      if (crit.length) { this.$q.notify({ type: 'warning', message: _tr('Критичні результати ({0}) верифікуються лише індивідуально з коментарем', [crit.length]) }); }
      const items = this.selected.filter(r => !isCritical(r.flag)).map(r => ({ id: r.orderTestId, label: r.testName || r.testCode, value: r.displayValue || r.value, flag: r.flag }));
      if (!items.length) return;
      try {
        const res = await verifyGroup(this.$api, items);
        if (!res) return;
        this.selected = [];
        this.load();
      } catch (e) { this.notifyError(e); }
    },
    rerun (row) { if (this.rerunOpen) return; this.activeRow = row; this.rerunOpen = true; },
    afterRerun ({ row, factor }) { this.notifyOk(_tr('Показник {0} відправлено на повтор{1}', [row.testCode, factor ? (' ' + _tr('з розведенням 1:')) + factor : ''])); this.load(); },
    askReject (row) { this.activeRow = row; this.rejectOpen = true; },
    async doReject (reason) { try { await this.$api.rejectResult(this.activeRow.orderTestId, reason); this.notifyOk(_tr('Результат відхилено')); this.load(); } catch (e) { this.notifyError(e); } }
  }
};
</script>
