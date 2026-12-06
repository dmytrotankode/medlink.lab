<template>
  <div class="workstation-page" :class="{ 'workstation-page--bench': view === 'md' }" data-testid="workstationPage" tabindex="0" @keydown.enter.exact="onEnter" @keydown.esc="onEsc">
    <page-header :title="$tr('Робочий стіл лаборанта')" icon="fas fa-microscope" :subtitle="$tr('Журнал досліджень: прийом результатів з аналізаторів, ручне введення, delta-check, автоверифікація')" :breadcrumbs="[{ label: $tr('Робочий стіл') }]">
      <q-btn data-guide-id="workstation-refresh" flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <q-btn outline dense color="primary" icon="add" :label="$tr('Нове замовлення')" data-testid="wsCreateOrder" @click="createOpen = true" />
      <q-btn data-testid="wsBatch" outline dense color="primary" icon="playlist_add" :label="selected.length ? $tr('Батч ({0})', [selected.length]) : $tr('Батчі')" @click="batchOpen = true" />
      <span class="inline-block">
        <q-btn unelevated dense color="teal-7" icon="verified" :label="$tr('Автоверифікація')" data-testid="wsAutoverify" :disable="!canAutoverify" @click="autoverify" />
        <q-tooltip>{{ canAutoverify ? $tr('Автоматично верифікує показники зі статусом «Є результат» (виділені або всі) за правилами; решту залишає лікарю') : rightHint }}</q-tooltip>
      </span>
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <!-- Зона A: тулбар фільтрів -->
    <div class="medlink-card q-pa-sm q-mb-sm">
      <div class="row q-col-gutter-sm items-center">
        <div class="col-12 col-md-3">
          <q-input ref="search" v-model="filters.search" dense outlined clearable :placeholder="$tr('Штрихкод, пацієнт, тест, № замовлення')" data-testid="wsSearch" @keyup.enter="load" @clear="load">
            <template v-slot:prepend><q-icon name="search" /></template>
          </q-input>
        </div>
        <div class="col-6 col-md-2"><q-select v-model="filters.sectionId" dense outlined clearable :label="$tr('Підрозділ')" :options="sectionOptions" emit-value map-options data-testid="wsSection" @input="load" /></div>
        <div class="col-6 col-md-2"><q-select data-guide-id="workstation-service" v-model="filters.profileId" dense outlined clearable use-input input-debounce="0" :label="$tr('Послуга')" :options="serviceOptionsShown" emit-value map-options data-testid="wsService" @filter="filterServices" @input="load" /></div>
        <div class="col-6 col-md-2"><q-select data-guide-id="workstation-status" v-model="filters.status" dense outlined clearable multiple :label="$tr('Статус')" :options="statusOptions" emit-value map-options data-testid="wsStatus" @input="load"><template v-slot:selected><span v-if="filters.status && filters.status.length" class="ellipsis">{{ statusSummary }}</span></template></q-select></div>
        <div class="col-6 col-md-2"><q-select data-guide-id="workstation-analyzer" v-model="filters.analyzerId" dense outlined clearable :label="$tr('Аналізатор')" :options="analyzerOptions" emit-value map-options @input="load" /></div>
        <div class="col-6 col-md-2"><q-select data-guide-id="workstation-flag" v-model="filters.flag" dense outlined clearable :label="$tr('Прапорець')" :options="flagOptions" emit-value map-options data-testid="wsFlag" @input="load" /></div>
        <div class="col-6 col-md-1"><q-toggle data-guide-id="workstation-cito" v-model="filters.cito" label="CITO" color="deep-orange-6" keep-color @input="load" /></div>
        <div class="col-12 col-md-auto row justify-end q-gutter-xs">
          <q-chip dense outline color="primary" icon="assignment">{{ $tr('{0} ряд.', [rows.length]) }}</q-chip>
          <q-chip dense outline color="negative" icon="warning">{{ $tr('Паніка {0}', [summary.panic || 0]) }}</q-chip>
          <q-chip dense outline color="warning" text-color="dark" icon="rate_review">{{ $tr('Лікар {0}', [summary.needsReview || 0]) }}</q-chip>
        </div>
        <div class="col-12 col-md-auto">
          <q-btn-toggle
            v-model="view"
            data-guide-id="workstation-view"
            data-testid="wsView"
            dense no-caps unelevated
            toggle-color="primary" color="grey-2" text-color="grey-9"
            :options="[{ value: 'tests', label: $tr('Показники'), icon: 'view_list' }, { value: 'md', label: $tr('За направленнями'), icon: 'folder_open' }]"
            @input="saveView"
          />
        </div>
      </div>
      <div v-if="filters.orderId || filters.testCode" class="q-mt-xs">
        <q-chip removable dense color="primary" text-color="white" icon="assignment" data-testid="wsOrderFilter" @remove="clearOrderFilter">{{ $tr('Лише направлення {0}{1}', [orderFilterLabel, filters.testCode ? (' ' + $tr('· показник {0}', [filters.testCode])) : '']) }}</q-chip>
      </div>
    </div>

    <!-- «За направленнями» (рішення 4): черга направлень зліва, показники вибраного справа; акордеон < 1200 px -->
    <div v-if="view === 'md'" class="ws-bench">
      <bench-workspace
        ref="bench"
        role="tech"
        :query="benchQuery"
        :prefs="benchPrefs"
        :filtered="benchFiltered"
        :focus-order-id="filters.orderId"
        @update-prefs="updateBenchPrefs"
        @open-order="openOrder"
        @rerun="rerun"
        @delete="askDelete"
        @edit-report="openEditor"
        @search="focusSearch"
        @reset-filters="resetFilters"
      />
    </div>

    <!-- Зона B: черга -->
    <div v-if="view !== 'md'" class="medlink-card q-mb-sm">
      <worklist-table
        ref="table"
        :rows="rows"
        :loading="loading"
        :selected.sync="selected"
        :selected-id="selectedRow && selectedRow.orderTestId"
        height="50vh"
        :group-by-order="view === 'orders'"
        @select="selectRow"
        @saved="onSaved"
        @verify="openVerify"
        @rerun="rerun"
        @reject="askReject"
        @delete="askDelete"
        @open-order="openOrder"
        @edit-report="openEditor"
      />
      <div data-guide-id="workstation-hintbar" class="row items-center q-px-sm q-py-xs text-caption text-grey-7 bg-grey-1">
        <q-space />
        <span v-if="selected.length" class="inline-block">
          <q-btn flat dense size="sm" color="green-8" icon="done_all" :label="$tr('Верифікувати обрані ({0})', [selected.length])" data-testid="wsVerifySelected" :disable="!!verifyReason" @click="verifySelected" />
          <q-tooltip v-if="verifyReason">{{ verifyReason }}</q-tooltip>
        </span>
        <q-btn v-if="selected.length" flat dense size="sm" color="deep-purple-6" icon="edit_note" :label="$tr('Встановити значення ({0})', [selected.length])" :disable="!canBulk" data-guide-id="ws-bulk" data-testid="wsBulk" @click="bulkMode = 'bulk'; bulkOpen = true" />
        <q-btn flat dense size="sm" color="deep-purple-6" icon="qr_code_scanner" :label="$tr('Сканувати — ввести')" :disable="!canBulk" data-guide-id="ws-scan" data-testid="wsScan" @click="bulkMode = 'scan'; bulkOpen = true" />
        <q-btn v-if="selected.length" flat dense size="sm" color="grey-8" icon="clear" :label="$tr('Зняти вибір')" @click="selected = []" />
      </div>
    </div>

    <!-- Зона C: деталі -->
    <worklist-detail
      v-if="view !== 'md'"
      :row="selectedRow"
      :order="selectedOrder"
      @edit="openEditor"
      @verify="openVerify"
      @autoverify="autoverifyOne"
      @history="showHistory"
      @interpret="interpretRow = $event; interpretOpen = true"
      @flag="flagRow = $event; flagOpen = true"
      @annul="annulRow"
      @open-order="openOrder"
      @order-action="onOrderAction"
    />

    <result-editor-dialog v-model="editorOpen" :row="activeRow" @saved="onSaved" />
    <verify-result-dialog v-model="verifyOpen" :row="activeRow" @verified="load" />
    <rerun-dialog v-model="rerunOpen" :row="activeRow" @done="afterRerun" @failed="notifyError" />
    <batch-dialog v-model="batchOpen" :items="selected" @created="selected = []" />
    <flag-override-dialog v-model="flagOpen" :row="flagRow" @saved="load" />
    <interpretation-dialog v-model="interpretOpen" :row="interpretRow" @saved="load" />
    <bulk-entry-dialog v-model="bulkOpen" :mode="bulkMode" :items="selected" @done="load" />
    <create-order-dialog v-model="createOpen" @created="onOrderCreated" />
    <confirm-dialog v-model="rejectOpen" :title="$tr('Відхилити результат')" :message="$tr('Результат {0} ({1}) буде відхилено.', [activeRow.testName || activeRow.testCode, activeRow.barcode])" :ok-label="$tr('Відхилити')" color="negative" icon="block" with-reason reason-required :reason-options="rejectionReasonNames" @confirm="doReject" />
    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити результат')" :message="$tr('Запис результату {0} буде видалено; тест повернеться до PENDING.', [activeRow.testName || activeRow.testCode])" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDelete" />
    <q-dialog v-model="historyOpen">
      <q-card style="min-width: 640px; max-width: 96vw">
        <q-card-section class="row items-center bg-grey-8 text-white q-py-sm"><div class="text-subtitle1">{{ $tr('Історія результату {0}', [activeRow.testName || activeRow.testCode]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section>
          <div v-if="activeRow.analysisStartedAt" class="text-body2 q-mb-sm" data-guide-id="analysis-start-line">{{ $tr('Початок аналітичного процесу:') }} <b>{{ activeRow.analysisStartedAt | datetime }}</b> <span class="text-grey-7">({{ activeRow.analysisStartSource === 'INSTRUMENT' ? $tr('за повідомленням приладу') : $tr('момент передачі завдання приладу') }})</span></div>
          <q-table :data="history" :columns="historyColumns" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" row-key="version" :no-data-label="$tr('Історії немає')" />
        </q-card-section>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { mapState } from 'vuex';
import apiMixin from '../../../mixins/apiMixin';
import reasonsMixin from '../../../mixins/reasonsMixin';
import WorklistTable from './WorklistTable.vue';
import WorklistDetail from './WorklistDetail.vue';
import BatchDialog from './BatchDialog.vue';
import BulkEntryDialog from './BulkEntryDialog.vue';
import InterpretationDialog from './InterpretationDialog.vue';
import FlagOverrideDialog from './FlagOverrideDialog.vue';
import ResultEditorDialog from '../../../components/results/ResultEditorDialog.vue';
import VerifyResultDialog from '../../../components/results/VerifyResultDialog.vue';
import CreateOrderDialog from '../orders/CreateOrderDialog.vue';
import { TEST_STATUS, FLAG, toOptions } from '../../../utils/statuses';
import { askReason } from '../../../utils/orderActions';
import { formatNumber, formatDateTime } from '../../../utils/format';
import { enterBlockReason, verifyBlockReason, allows, resultRulesContext, AUTOVERIFY_OPERATION, RIGHT_HINT } from '../../../utils/resultRules';
import { serializeView, parseView, mergeSavedRow } from '../../../utils/worklistView';
import BenchWorkspace from '../../../components/bench/BenchWorkspace.vue';
import { loadPrefs, normalizePrefs, debouncedSaver } from '../../../utils/benchPrefs';

// Режим («За направленнями» за замовчуванням | «Показники») — особисте налаштування bench.layout (рішення 4.2)
const viewOf = mode => (mode === 'tests' ? 'tests' : 'md');

export default {
  name: 'LabWorkstation',
  mixins: [apiMixin, reasonsMixin],
  components: { BenchWorkspace, FlagOverrideDialog, InterpretationDialog, BulkEntryDialog, WorklistTable, WorklistDetail, BatchDialog, ResultEditorDialog, VerifyResultDialog, CreateOrderDialog },
  data () {
    return {
      rows: [],
      total: 0,
      selected: [],
      bulkOpen: false,
      bulkMode: 'bulk',
      interpretOpen: false,
      interpretRow: null,
      flagOpen: false,
      flagRow: null,
      selectedRow: null,
      selectedOrder: null,
      activeRow: {},
      viewReady: false,
      persistTimer: null,
      filters: { search: '', status: null, analyzerId: null, flag: null, cito: false, sectionId: null, profileId: null, orderId: null, testCode: null },
      orderFilterLabel: '',
      view: 'md',
      benchPrefs: normalizePrefs(null, 'bench'),
      benchSaver: null,
      sections: [],
      statusOptions: toOptions(TEST_STATUS),
      flagOptions: [{ value: 'ANY_DEVIATION', label: _tr('Будь-яке відхилення') }].concat(toOptions(FLAG)),
      serviceFilterText: '',
      editorOpen: false, verifyOpen: false, rerunOpen: false, batchOpen: false, createOpen: false, rejectOpen: false, deleteOpen: false, historyOpen: false,
      history: [],
      historyColumns: [
        { name: 'version', label: _tr('Версія'), field: 'version', align: 'left' },
        { name: 'value', label: _tr('Значення'), field: r => r.numericValue !== null && r.numericValue !== undefined ? formatNumber(r.numericValue) : (r.stringValue || r.value || '—'), align: 'right' },
        { name: 'flag', label: _tr('Прапорець'), field: 'flag', align: 'left' },
        { name: 'at', label: _tr('Коли'), field: r => formatDateTime(r.enteredAt || r.at), align: 'left' },
        { name: 'by', label: _tr('Хто'), field: r => r.enteredByName || r.enteredById || r.userId || '—', align: 'left' },
        { name: 'comment', label: _tr('Коментар'), field: r => r.operatorComment || r.verificationComment || r.comment || '', align: 'left' }
      ]
    };
  },
  computed: {
    ...mapState('laboratory', ['summary', 'analyzers']),
    rules () { return resultRulesContext(this.$store); },
    canAutoverify () { return allows(this.rules.rights, AUTOVERIFY_OPERATION); },
    canBulk () { return allows(this.rules.rights, 'ResultsBulkEnter'); },
    rightHint () { return RIGHT_HINT; },
    benchQuery () {
      const f = this.filters;
      return { search: f.search || null, status: f.status && f.status.length ? f.status.join(',') : null, analyzerId: f.analyzerId, flag: f.flag, cito: f.cito ? true : null, labSectionId: f.sectionId, profileId: f.profileId };
    },
    benchFiltered () { const f = this.filters; return !!(f.search || (f.status && f.status.length) || f.analyzerId || f.flag || f.cito || f.sectionId || f.profileId); },
    verifyReason () { return verifyBlockReason(this.rules.rights, this.rules.roles, this.rules.clinic); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); },
    sectionOptions () { return this.sections.map(s => ({ value: s.id, label: s.name })); },
    serviceOptions () { return this.$store.getters['dictionaries/options']('profiles'); },
    serviceOptionsShown () {
      const t = (this.serviceFilterText || '').toLowerCase();
      return t ? this.serviceOptions.filter(o => String(o.label || '').toLowerCase().includes(t)) : this.serviceOptions;
    },
    statusSummary () {
      const st = this.filters.status || [];
      return st.map(v => (this.statusOptions.find(o => o.value === v) || {}).label || v).join(', ');
    }
  },
  created () {
    const q = this.$route.query;
    if (q.search) this.filters.search = q.search;
    if (q.status) this.filters.status = String(q.status).split(',').filter(Boolean);
    if (q.flag) this.filters.flag = q.flag;
    if (q.analyzerId) this.filters.analyzerId = q.analyzerId;
    if (q.profileId) this.filters.profileId = q.profileId;
    if (q.sectionId) this.filters.sectionId = q.sectionId;
    // ?orderId= — перехід з картки направлення («Відкрити на робочому столі») і з розрізів «Роботи за направленнями»
    if (q.orderId) { this.filters.orderId = q.orderId; this.orderFilterLabel = q.orderNumber || ''; }
    if (q.testCode) this.filters.testCode = q.testCode;
    if (q.view === 'orders' || q.view === 'md' || q.view === 'tests') this.view = viewOf(q.view);
    this.benchSaver = debouncedSaver(this.$api, 'bench');
    this.$store.dispatch('dictionaries/load', 'tests');
    this.$store.dispatch('dictionaries/load', 'profiles');
    this.$api.sections().then(r => { this.sections = this.asList(r); }).catch(() => {});
    const explicitView = !!q.view;
    Promise.all([this.restoreView(), loadPrefs(this.$api, 'bench')]).then(([, prefs]) => {
      this.benchPrefs = prefs;
      if (!explicitView) this.view = viewOf(prefs.mode);
      this.viewReady = true;
      this.load();
    });
  },
  watch: {
    // FR-WRK-009: режим і фільтри запам'ятовуються для користувача (me/preferences)
    view () { this.persistView(); },
    filters: { deep: true, handler () { this.persistView(); } }
  },
  methods: {
    async load () {
      if (this.view === 'md') {
        if (this.$refs.bench) this.$refs.bench.refresh();
        this.$store.dispatch('laboratory/refreshStatus');
        return;
      }
      const res = await this.callApi(() => this.$api.getWorklist({
        status: this.filters.status && this.filters.status.length ? this.filters.status.join(',') : null,
        profileId: this.filters.profileId,
        analyzerId: this.filters.analyzerId,
        flag: this.filters.flag,
        cito: this.filters.cito ? true : null,
        labSectionId: this.filters.sectionId,
        orderId: this.filters.orderId,
        testCode: this.filters.testCode,
        search: this.filters.search,
        page: 1,
        pageSize: 2000
      }));
      if (res === undefined) return;
      this.rows = this.asList(res);
      this.total = this.asTotal(res, this.rows.length);
      if (this.selectedRow) {
        const fresh = this.rows.find(r => r.orderTestId === this.selectedRow.orderTestId);
        this.selectedRow = fresh || null;
      }
      this.$store.dispatch('laboratory/refreshStatus');
    },
    async selectRow (row) {
      this.selectedRow = row;
      if (row && row.orderId && (!this.selectedOrder || this.selectedOrder.id !== row.orderId)) {
        try { this.selectedOrder = await this.$api.getOrder(row.orderId); } catch (e) { this.selectedOrder = null; }
      } else if (row && !row.orderId) {
        this.selectedOrder = null;
      }
    },
    onEnter (e) {
      if (this.view === 'md') return;
      if (['INPUT', 'TEXTAREA', 'SELECT'].includes((e.target.tagName || '').toUpperCase())) return;
      if (this.$refs.table) this.$refs.table.editSelected();
    },
    onEsc () { if (this.view !== 'md' && this.$refs.table) this.$refs.table.cancelEdit(); },
    onSaved (payload) {
      const result = payload && payload.result ? payload.result : payload;
      if (result && result.orderTestId) {
        const idx = this.rows.findIndex(r => r.orderTestId === result.orderTestId);
        if (idx >= 0) this.$set(this.rows, idx, mergeSavedRow(this.rows[idx], result)); // «№ журналу» не затирається відповіддю збереження
        if (this.selectedRow && this.selectedRow.orderTestId === result.orderTestId) this.selectedRow = this.rows[idx];
        if (result.flag === 'CRIT_LOW' || result.flag === 'CRIT_HIGH') {
          this.$q.notify({ type: 'negative', icon: 'warning', message: _tr('ПАНІКА: {0} = {1} {2} — потрібен дзвінок лікарю', [result.testName || result.testCode, formatNumber(result.value), result.unit || '']), timeout: 8000, actions: [{ label: _tr('Паніка'), color: 'white', handler: () => this.$router.push({ name: 'lab-validation', query: { tab: 'panic' } }) }] });
        }
      } else {
        this.load();
      }
      this.$store.dispatch('laboratory/refreshStatus');
    },
    openEditor (row) {
      const reason = enterBlockReason(row, this.rules.rights);
      if (reason) { this.$q.notify({ type: 'warning', message: reason, timeout: 5000 }); return; }
      this.activeRow = row; this.editorOpen = true;
    },
    openVerify (row) {
      if (this.verifyReason) { this.$q.notify({ type: 'warning', message: this.verifyReason, timeout: 5000 }); return; }
      this.activeRow = row; this.verifyOpen = true;
    },
    rerun (row) {
      if (this.rerunOpen) return;
      this.activeRow = row; this.rerunOpen = true;
    },
    afterRerun ({ row, factor }) { this.notifyOk(_tr('Показник {0} відправлено на повтор{1}', [row.testName || row.testCode, factor ?(' ' + _tr('з розведенням 1:')) + factor : ''])); this.load(); },
    askReject (row) { this.activeRow = row; this.rejectOpen = true; },
    async doReject (reason) {
      try { await this.$api.rejectResult(this.activeRow.orderTestId, reason); this.notifyOk(_tr('Результат відхилено')); this.load(); } catch (e) { this.notifyError(e); }
    },
    askDelete (row) { this.activeRow = row; this.deleteOpen = true; },
    async doDelete () {
      try { await this.$api.deleteResult(this.activeRow.orderTestId); this.notifyOk(_tr('Результат видалено')); this.load(); } catch (e) { this.notifyError(e); }
    },
    async autoverify () {
      try {
        const ids = this.selected.length ? this.selected.map(r => r.orderTestId) : undefined;
        const res = await this.$api.autoverify(ids);
        const blocked = (res && res.blocked) || [];
        this.$q.notify({ type: blocked.length ? 'warning' : 'positive', message: _tr('Автоверифіковано: {0}; заблоковано: {1}{2}', [(res && res.verified) || 0, blocked.length, blocked.length ? ' — ' + blocked.slice(0, 3).map(b => b.reason).join('; ') : '']), timeout: 6000 });
        this.load();
      } catch (e) { this.notifyError(e); }
    },
    async autoverifyOne (row) {
      try {
        const res = await this.$api.autoverify([row.orderTestId]);
        const blocked = (res && res.blocked) || [];
        this.$q.notify({ type: blocked.length ? 'warning' : 'positive', message: blocked.length ? _tr('Заблоковано: {0}', [blocked[0].reason]) : _tr('Автоверифіковано') });
        this.load();
      } catch (e) { this.notifyError(e); }
    },
    /** FR-GAP-011: анулювання верифікованого результату з обов'язковою причиною; виданий бланк відкликається */
    annulRow (row) {
      this.$q.dialog({
        title: _tr('Анулювати результат {0}', [row.testName || row.testCode]),
        message: _tr('Результат буде відкликано з бланка, пацієнт його не побачить, в ЕМК піде подія. Вкажіть причину (мінімум 5 символів).'),
        prompt: { model: '', type: 'text', isValid: v => v.trim().length >= 5 }, cancel: true, persistent: true
      }).onOk(async reason => {
        try {
          const res = await this.$api.annulResult(row.orderTestId, reason);
          ((res && res.warnings) || []).forEach(m => this.$q.notify({ type: 'warning', message: m, timeout: 8000 }));
          this.notifyOk(_tr('Результат анульовано'));
          this.load();
        } catch (e) { this.notifyError(e); }
      });
    },
    async verifySelected () {
      try {
        const res = await this.$api.verifyBatch(this.selected.map(r => r.orderTestId));
        const skipped = (res && res.skipped) || [];
        this.$q.notify({ type: skipped.length ? 'warning' : 'positive', message: _tr('Верифіковано: {0}; пропущено: {1}{2}', [(res && res.verified) || 0, skipped.length, skipped.length ? ' — ' + skipped.slice(0, 3).map(s => s.reason).join('; ') : '']), timeout: 6000 });
        this.selected = [];
        this.load();
      } catch (e) { this.notifyError(e); }
    },
    async showHistory (row) {
      this.activeRow = row; this.historyOpen = true; this.history = [];
      try { this.history = this.asList(await this.$api.resultHistory(row.orderTestId)); } catch (e) { this.notifyError(e); }
    },
    openOrder (row) { if (row.orderId) this.$router.push({ name: 'lab-order-card', params: { id: row.orderId }, query: { tab: 'tests' } }); else this.$q.notify({ type: 'warning', message: _tr('Не вдалося відкрити направлення: рядок не пов’язано із направленням') }); },
    /** Відновлює збережений режим і фільтри, якщо екран відкрито без явних параметрів переходу */
    async restoreView () {
      const q = this.$route.query;
      if (q.search || q.status || q.flag || q.analyzerId || q.profileId || q.sectionId || q.orderId || q.testCode || q.view) return;
      try {
        const pref = await this.$api.myPreference('work.view');
        if (!pref || !pref.value) return;
        const v = parseView(pref.value);
        Object.assign(this.filters, v.filters);
      } catch (e) { /* налаштування недоступні — працюємо зі значеннями за замовчуванням */ }
    },
    persistView () {
      if (!this.viewReady) return;
      clearTimeout(this.persistTimer);
      this.persistTimer = setTimeout(() => { this.$api.setMyPreference('work.view', serializeView(this.view, this.filters)).catch(() => {}); }, 600);
    },
    filterServices (val, update) { update(() => { this.serviceFilterText = val || ''; }); },
    saveView (v) {
      this.updateBenchPrefs({ mode: v === 'tests' ? 'tests' : (this.benchPrefs.mode === 'acc' ? 'acc' : 'md') });
      if (v === 'tests') this.$nextTick(() => this.load());
    },
    updateBenchPrefs (patch) {
      this.benchPrefs = normalizePrefs({ ...this.benchPrefs, ...patch }, 'bench');
      if (this.benchSaver) this.benchSaver(this.benchPrefs);
    },
    focusSearch () { if (this.$refs.search) this.$refs.search.focus(); },
    resetFilters () {
      Object.assign(this.filters, { search: '', status: null, analyzerId: null, flag: null, cito: false, sectionId: null, profileId: null });
    },
    clearOrderFilter () {
      this.filters.orderId = null; this.filters.testCode = null; this.orderFilterLabel = '';
      const q = { ...this.$route.query }; delete q.orderId; delete q.orderNumber; delete q.testCode;
      this.$router.replace({ query: q }).catch(() => {});
      this.load();
    },
    onOrderCreated (order) { this.load(); if (order && order.id) this.$router.push({ name: 'lab-order-card', params: { id: order.id }, query: { labels: 1 } }); },
    async onOrderAction ({ row, action }) {
      switch (action) {
        case 'ENTER_RESULT': this.openEditor(row); break;
        case 'VERIFY': this.openVerify(row); break;
        case 'RERUN': this.rerun(row); break;
        case 'REJECT': this.askReject(row); break;
        case 'RELEASE':
          if (!row.orderId) return;
          try { await this.$api.releaseOrder(row.orderId); this.notifyOk(_tr('Результати видано')); this.load(); } catch (e) { this.notifyError(e); }
          break;
        case 'REOPEN':
          if (!row.orderId) return;
          {
            const reason = await askReason(this.$q, _tr('Повернути замовлення в роботу?'), _tr('Причина повернення фіксується в журналі аудиту.'));
            if (!reason) return;
            try { await this.$api.reopenOrder(row.orderId, reason); this.notifyOk(_tr('Повернуто в роботу')); this.load(); } catch (e) { this.notifyError(e); }
          }
          break;
        default: this.openOrder(row);
      }
    }
  }
};
</script>

<style scoped>
.workstation-page:focus { outline: none; }
.ws-bench { height: calc(100vh - 230px); min-height: 520px; }
</style>
