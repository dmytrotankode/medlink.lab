<template>
  <div class="bw" data-testid="benchWorkspace">
    <q-resize-observer @resize="onResize" />
    <div v-if="!accordion" class="bw-split">
      <q-splitter :value="prefs.splitter" unit="px" :limits="[260, 480]" class="full-height" separator-class="bw-gutter" @input="onSplitter">
        <template v-slot:before>
          <div class="bw-queue">
            <div class="bw-qh">
              <span class="text-weight-bold">{{ $tr('Направлення') }}</span>
              <span class="text-grey-7">· {{ items.length }}</span>
              <q-space />
              <q-linear-progress v-if="loading && items.length" indeterminate size="2px" class="bw-qprog" />
            </div>
            <order-queue-list
              ref="queue"
              class="bw-qlist"
              :items="items"
              :selected-id="selectedId"
              :queue-number="prefs.queueNumber"
              :loading="loading"
              :filtered="filtered"
              :empty-text="emptyText"
              @select="select"
              @enter="toGrid"
              @zone="zone = $event"
              @reset-filters="$emit('reset-filters')"
            />
          </div>
        </template>
        <template v-slot:after>
          <order-detail-pane
            ref="pane"
            :detail="detail"
            :loading="detailLoading"
            :role="role"
            :prefs="prefs"
            :columns="cols.columns"
            :source-icon="cols.sourceIcon"
            :reviewed="reviewed"
            :selected.sync="selectedTests"
            :verifying="verifying"
            :verify-block="verifyBlock"
            :empty-text="items.length ? $tr('Виберіть направлення в черзі') : ''"
            v-on="paneListeners"
          />
        </template>
      </q-splitter>
    </div>
    <div v-else class="bw-acc">
      <div class="bw-qh">
        <span class="text-weight-bold">{{ $tr('Направлення') }}</span>
        <span class="text-grey-7">· {{ items.length }}</span>
      </div>
      <order-queue-list
        ref="queue"
        accordion
        :items="items"
        :selected-id="selectedId"
        :queue-number="prefs.queueNumber"
        :loading="loading"
        :filtered="filtered"
        :empty-text="emptyText"
        @select="select"
        @enter="toGrid"
        @zone="zone = $event"
        @reset-filters="$emit('reset-filters')"
      >
        <template v-slot:expanded>
          <order-detail-pane
            ref="pane"
            :fill="false"
            :detail="detail"
            :loading="detailLoading"
            :role="role"
            :prefs="prefs"
            :columns="cols.columns"
            :source-icon="cols.sourceIcon"
            :reviewed="reviewed"
            :selected.sync="selectedTests"
            :verifying="verifying"
            :verify-block="verifyBlock"
            v-on="paneListeners"
          />
        </template>
      </order-queue-list>
    </div>
    <keymap-overlay v-model="keymapOpen" />
    <verify-result-dialog v-if="role === 'doctor'" v-model="verifyRowOpen" :row="verifyRow" @verified="afterVerify" />
    <critical-notice-dialog v-model="noticeOpen" :result="actionRow" @saved="afterRowAction" />
    <change-analyzer-dialog v-model="analyzerOpen" :row="actionRow" @done="afterRowAction" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import OrderQueueList from './OrderQueueList.vue';
import OrderDetailPane from './OrderDetailPane.vue';
import KeymapOverlay from './KeymapOverlay.vue';
import VerifyResultDialog from '../results/VerifyResultDialog.vue';
import CriticalNoticeDialog from '../critical/CriticalNoticeDialog.vue';
import ChangeAnalyzerDialog from '../analyzers/ChangeAnalyzerDialog.vue';
import { benchApi } from '../../services/benchApi';
import { columnsForWidth } from '../../utils/benchColumns';
import { createScanner, loadScannerSettings } from '../../utils/barcodeScanner';
import { benchKeyAction } from '../../utils/benchKeys';
import { mergeSavedRow } from '../../utils/worklistView';

const ACCORDION_BELOW = 1200;
const DEV = ['LOW', 'HIGH', 'ABNORMAL'];

/**
 * Робоче місце «За направленнями» (рішення 4): ліва черга направлень + права таблиця показників (master-detail),
 * акордеон при ширині < 1200 px. Спільне для лаборанта (role="tech") і лікаря на верифікації (role="doctor").
 */
export default {
  name: 'BenchWorkspace',
  components: { OrderQueueList, OrderDetailPane, KeymapOverlay, VerifyResultDialog, CriticalNoticeDialog, ChangeAnalyzerDialog },
  props: {
    role: { type: String, default: 'tech' },
    /** Параметри черги: search, status, analyzerId, profileId, labSectionId, flag, cito, state */
    query: { type: Object, default: () => ({}) },
    prefs: { type: Object, required: true },
    filtered: { type: Boolean, default: false },
    /** Відкрити це направлення (перехід з картки направлення) */
    focusOrderId: { type: String, default: null },
    verifyBlock: { type: String, default: '' }
  },
  data () {
    return {
      items: [], loading: false, selectedId: null, detail: null, detailLoading: false,
      width: 0, zone: 'queue', reviewed: {}, selectedTests: [], verifying: false,
      keymapOpen: false, verifyRowOpen: false, verifyRow: {}, noticeOpen: false, analyzerOpen: false, actionRow: null, timer: null, scanner: null, lastPlace: null
    };
  },
  computed: {
    accordion () { return this.prefs.mode === 'acc' || (this.width > 0 && this.width < ACCORDION_BELOW); },
    detailWidth () { return this.accordion ? this.width - 8 : this.width - this.prefs.splitter - 8; },
    cols () {
      const r = columnsForWidth(Math.max(600, this.detailWidth), this.prefs.columns);
      return { columns: r.columns, sourceIcon: r.sourceIcon };
    },
    emptyText () {
      if (this.role === 'doctor') return this.query.state === 'done' ? _tr('Немає верифікованих направлень за цими фільтрами') : _tr('Усі направлення опрацьовано');
      return this.filtered ? _tr('Немає направлень за цими фільтрами') : _tr('Усі направлення опрацьовано');
    },
    paneListeners () {
      return {
        saved: this.onSaved,
        review: this.onReview,
        'verify-row': this.openVerifyRow,
        'verify-order': this.verifyOrder,
        'update-prefs': p => this.$emit('update-prefs', p),
        scanner: s => { this.scanner = createScanner(s); },
        rerun: r => this.$emit('rerun', this.withPatient(r)),
        delete: r => this.$emit('delete', this.withPatient(r)),
        'edit-report': r => this.$emit('edit-report', this.withPatient(r)),
        'open-order': r => this.$emit('open-order', r),
        'critical-notice': r => { this.actionRow = this.withPatient(r); this.noticeOpen = true; },
        'change-analyzer': r => { this.actionRow = this.withPatient(r); this.analyzerOpen = true; },
        'to-queue': () => this.toQueue(),
        'order-filled': () => this.onOrderFilled(),
        zone: z => { this.zone = z; }
      };
    }
  },
  watch: {
    // computed-фільтр сторінки перебудовується й без зміни значень — перезавантажувати чергу лише при справжній зміні
    query: { deep: true, handler (v) { const key = JSON.stringify(v || {}); if (key === this.queryKey) return; this.queryKey = key; this.loadQueue(); } }
  },
  created () { this.queryKey = JSON.stringify(this.query || {}); this.queueSeq = 0; this.queueBusy = 0; },
  mounted () {
    this.scanner = createScanner(loadScannerSettings());
    window.addEventListener('keydown', this.onScanKey, true);
    window.addEventListener('keydown', this.onGlobalKey);
    // фонове оновлення не накладається на запит, що ще виконується
    this.timer = setInterval(() => { if (!document.hidden && !this.queueBusy) this.loadQueue(true); }, 30000);
    this.loadQueue();
  },
  beforeDestroy () {
    window.removeEventListener('keydown', this.onScanKey, true);
    window.removeEventListener('keydown', this.onGlobalKey);
    clearInterval(this.timer); this.timer = null;
    clearTimeout(this._savedTimer);
    this.queueSeq++; // відповіді, що надійдуть після закриття, ігноруються
  },
  methods: {
    onResize (s) { this.width = s.width; },
    /** Після запису сповіщення чи зміни приладу — оновити показники направлення і чергу */
    afterRowAction () { this.loadDetail(); this.loadQueue(true); },
    onSplitter (v) { this.$emit('update-prefs', { splitter: v }); },
    withPatient (r) {
      const h = this.detail ? this.detail.header : {};
      return { ...r, patientName: r.patientName || h.patientName, patientAgeGender: r.patientAgeGender || h.patientAgeGender };
    },
    /** Перезавантаження черги без втрати вибору; quiet — фонове оновлення раз на 30 с */
    async loadQueue (quiet) {
      if (!quiet) this.loading = true;
      const seq = ++this.queueSeq;
      this.queueBusy++;
      try {
        const res = await benchApi.ordersQueue({ ...this.query, scope: this.role === 'doctor' ? 'verify' : 'bench' });
        if (seq !== this.queueSeq) return; // застаріла відповідь (фільтр змінився чи компонент закрито)
        // рядки черги лише читаються — заморожений масив Vue не робить реактивним (сотні направлень кожні 30 с)
        this.items = Object.freeze((res && res.items) || []);
        this.$emit('count', this.items.length);
        if (this.focusOrderId && !this.selectedId) {
          const it = this.items.find(i => i.orderId === this.focusOrderId);
          if (it) this.select(it, true); else { this.selectedId = this.focusOrderId; this.loadDetail(); }
        }
        if (!this.selectedId && this.items.length && !quiet) this.select(this.items[0], true);
      } catch (e) {
        if (!quiet && seq === this.queueSeq) this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Немає зв\'язку з сервером'), timeout: 4000 });
      } finally {
        this.queueBusy--;
        if (seq === this.queueSeq) this.loading = false;
      }
    },
    async select (it, keepFocus) {
      if (!it) return;
      if (this.selectedId !== it.orderId) { this.reviewed = {}; this.selectedTests = []; }
      this.selectedId = it.orderId;
      await this.loadDetail();
      if (!keepFocus && this.zone !== 'queue' && this.$refs.queue) this.$refs.queue.focus();
    },
    async loadDetail () {
      if (!this.selectedId) { this.detail = null; return; }
      const id = this.selectedId;
      this.detailLoading = true;
      try {
        const d = await benchApi.orderDetail(id);
        if (this.selectedId === id) this.detail = d;
      } catch (e) {
        if (this.selectedId === id) { this.detail = null; this.$q.notify({ type: 'warning', message: e.userMessage || _tr('Не вдалося відкрити направлення'), timeout: 4000 }); }
      } finally { this.detailLoading = false; }
    },
    refresh () { this.loadQueue(true); this.loadDetail(); },
    pane () { return this.$refs.pane || null; },
    toGrid () { this.$nextTick(() => { const p = this.pane(); if (p) p.focusFirst(); }); },
    toQueue () { this.zone = 'queue'; if (this.$refs.queue) this.$refs.queue.focus(); },
    onSaved (row, result) {
      if (this.detail) {
        const i = this.detail.tests.findIndex(t => t.orderTestId === row.orderTestId);
        if (i >= 0) this.$set(this.detail.tests, i, mergeSavedRow(this.detail.tests[i], result || {}));
      }
      // лічильники черги й позначки (✎, прапорці) — з сервера
      clearTimeout(this._savedTimer);
      this._savedTimer = setTimeout(() => this.refresh(), 600);
    },
    onOrderFilled () { this.$q.notify({ type: 'positive', message: _tr('Усі показники направлення мають результат'), timeout: 2000 }); },
    onReview (row, on) { this.$set(this.reviewed, row.orderTestId, !!on); },
    openVerifyRow (row) { this.verifyRow = this.withPatient(row); this.verifyRowOpen = true; },
    afterVerify () { this.refresh(); },
    async verifyOrder (rows) {
      if (this.verifyBlock) { this.$q.notify({ type: 'warning', message: this.verifyBlock }); return; }
      const list = rows || (this.detail ? this.detail.tests : []);
      if (!list.length) return;
      this.verifying = true;
      try {
        const items = list.map(r => ({ id: r.orderTestId, label: r.testName || r.testCode, value: r.value, flag: r.flag }));
        const deviating = items.filter(i => DEV.includes(i.flag));
        let res;
        let confirmed = deviating.filter(i => this.reviewed[i.id]).map(i => i.id);
        const unreviewed = deviating.filter(i => !this.reviewed[i.id]);
        // відхилення, не переглянуті лікарем (✓), — лише після явного підтвердження переліку
        if (unreviewed.length) {
          if (!(await this.confirmDeviations(unreviewed))) return;
          confirmed = deviating.map(i => i.id);
        }
        try {
          res = await this.$api.verifyBatch(items.map(i => i.id), confirmed);
        } catch (e) {
          const data = e && e.response && e.response.data;
          if (!(e.response && e.response.status === 409 && data && data.code === 'ABNORMAL_CONFIRM_REQUIRED')) throw e;
          const ids = (data.errors && data.errors.abnormalIds) || [];
          const list = items.filter(i => ids.includes(i.id));
          if (!(await this.confirmDeviations(list.length ? list : items))) return;
          res = await this.$api.verifyBatch(items.map(i => i.id), ids);
        }
        const skipped = (res && res.skipped) || [];
        if (skipped.length) {
          const names = {}; items.forEach(i => { names[i.id] = i.label; });
          this.$q.dialog({ title: _tr('Верифіковано {0}, потребують окремої верифікації {1}', [(res && res.verified) || 0, skipped.length]), message: skipped.map(s => `${names[s.id] || s.testCode || ''}: ${s.reason}`).join('\n'), style: 'white-space: pre-line' });
        } else this.$q.notify({ type: 'positive', message: _tr('Направлення верифіковано: {0}', [(res && res.verified) || items.length]), timeout: 3000 });
        const skippedCount = ((res && res.skipped) || []).length;
        await this.loadQueue(true);
        if (!skippedCount) this.nextOrder(1, true);
        else this.loadDetail();
      } catch (e) {
        this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося верифікувати'), timeout: 5000 });
      } finally { this.verifying = false; }
    },
    confirmDeviations (list) {
      return new Promise(resolve => {
        let done = false;
        this.$q.dialog({
          title: _tr('Підтвердьте відхилення'),
          message: list.map(i => `${i.label}${i.value !== null && i.value !== undefined ? ' ' + i.value : ''} (${i.flag})`).join('\n'),
          style: 'white-space: pre-line',
          ok: { label: _tr('Верифікувати з відхиленнями'), color: 'primary' },
          cancel: { label: _tr('Скасувати'), flat: true },
          persistent: true
        }).onOk(() => { done = true; resolve(true); }).onDismiss(() => { if (!done) resolve(false); });
      });
    },
    nextOrder (delta, afterDone) {
      if (!this.items.length) { this.selectedId = null; this.detail = null; return; }
      let i = this.items.findIndex(x => x.orderId === this.selectedId);
      if (i < 0) i = afterDone ? -1 : 0;
      const n = this.items[Math.min(this.items.length - 1, Math.max(0, i + delta))];
      if (n) this.select(n, true).then(() => { if (afterDone) this.toGrid(); });
    },
    nextActionOrder () {
      const i = this.items.findIndex(x => x.orderId === this.selectedId);
      const need = it => (this.role === 'doctor' ? it.awaitingDoctor > 0 : it.withResult < it.total);
      const n = this.items.slice(i + 1).find(need) || this.items.slice(0, Math.max(0, i)).find(need);
      if (n) this.select(n, true).then(() => this.toGrid());
    },
    oldestCito () {
      const list = this.items.filter(i => i.isCito).sort((a, b) => new Date(a.citoDueAt || a.receivedAt || 0) - new Date(b.citoDueAt || b.receivedAt || 0));
      if (!list.length) { this.$q.notify({ type: 'info', message: _tr('CITO-направлень у черзі немає'), timeout: 2000 }); return; }
      this.lastPlace = this.selectedId;
      this.select(list[0], true).then(() => this.toGrid());
    },
    dialogOpen () { return !!document.querySelector('.q-dialog__inner'); },
    /** Сканер: перехоплення у фазі захоплення, щоб штрихкод не потрапив у значення показника */
    onScanKey (e) {
      if (!this.scanner || this.dialogOpen()) return;
      const r = this.scanner.feed(e, performance.now());
      if (!r) return;
      if (r.type === 'capture') { e.preventDefault(); e.stopPropagation(); return; }
      e.preventDefault(); e.stopPropagation();
      const p = this.pane(); const g = p && p.grid();
      if (g && g.editingId) g.cancelEdit();
      this.onBarcode(r.code);
    },
    async onBarcode (code) {
      let hit;
      try { hit = await benchApi.byBarcode(code); } catch (e) { this.$q.notify({ type: 'warning', message: _tr('Пробірку {0} не знайдено', [code]), timeout: 4000 }); return; }
      if (!hit.received) { this.$q.notify({ type: 'warning', message: _tr('Пробу не прийнято в лабораторії'), timeout: 5000 }); return; }
      const it = this.items.find(i => i.orderId === hit.orderId);
      if (it) { await this.select(it, true); this.toGrid(); return; }
      this.$q.notify({
        type: 'info', timeout: 8000, message: _tr('Пробірка {0} не входить у поточний фільтр', [code]),
        actions: [{ label: _tr('Показати'), color: 'white', handler: () => { this.$emit('reset-filters'); this.selectedId = hit.orderId; this.loadDetail().then(() => this.toGrid()); } }]
      });
    },
    onGlobalKey (e) {
      if (this.dialogOpen() || e.defaultPrevented) return;
      const inInput = ['INPUT', 'TEXTAREA', 'SELECT'].includes(((e.target && e.target.tagName) || '').toUpperCase());
      const zone = inInput ? 'input' : this.zone;
      const a = benchKeyAction(e, zone === 'grid' ? 'none' : zone, this.role);
      if (!a) return;
      const run = fn => { e.preventDefault(); fn(); };
      switch (a) {
        case 'help': run(() => { this.keymapOpen = true; }); break;
        case 'focusGrid': if (zone !== 'queue' || e.code === 'F6') run(() => this.toGrid()); break;
        case 'focusQueue': run(() => this.toQueue()); break;
        case 'search': run(() => this.$emit('search')); break;
        case 'nextOrder': run(() => this.nextOrder(1)); break;
        case 'prevOrder': run(() => this.nextOrder(-1)); break;
        case 'nextActionOrder': run(() => this.nextActionOrder()); break;
        case 'oldestCito': run(() => this.oldestCito()); break;
        case 'verifyOrder': if (this.role === 'doctor' && this.detail) run(() => this.$refs.pane && this.verifyOrder(this.$refs.pane.toVerify)); break;
        default: break;
      }
    }
  }
};
</script>

<style>
.bw { position: relative; height: 100%; min-height: 0; }
.bw-split { height: 100%; background: #fff; border: 1px solid #e3e8ef; border-radius: 6px; overflow: hidden; }
.bw-gutter { background: #e3e8ef !important; width: 3px !important; }
.bw-queue { display: flex; flex-direction: column; height: 100%; }
.bw-qh { height: 36px; display: flex; align-items: center; gap: 6px; padding: 0 10px; border-bottom: 1px solid #e3e8ef; background: #f8fafc; flex: none; position: relative; }
.bw-qprog { position: absolute; left: 0; right: 0; bottom: 0; }
.bw-qlist { flex: 1; min-height: 0; }
.bw-acc { background: #fff; border: 1px solid #e3e8ef; border-radius: 6px; height: 100%; display: flex; flex-direction: column; overflow: hidden; }
.bw-acc .bq-list { flex: 1; min-height: 0; }
.bw-acc .bdp-grid { max-height: 60vh; }
</style>
