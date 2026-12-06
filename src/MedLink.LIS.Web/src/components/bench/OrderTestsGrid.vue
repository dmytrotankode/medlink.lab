<template>
  <div class="bg-wrap" tabindex="0" data-testid="benchGrid" @keydown="onKey" @focusin="$emit('zone', editingId ? 'input' : 'grid')">
    <table class="bg-t">
      <colgroup>
        <col v-for="c in cols" :key="c.name" :style="{ width: c.width + 'px' }">
      </colgroup>
      <thead>
        <tr>
          <th v-for="c in cols" :key="c.name" :class="c.align === 'right' ? 'text-right' : ''">{{ c.label }}</th>
        </tr>
      </thead>
      <tbody>
        <template v-for="g in groups">
          <tr :key="'g:' + g.key" class="bg-sub">
            <td :colspan="cols.length">{{ g.name }}<span v-if="g.analyzer" class="bg-sub-m"> · {{ g.analyzer }}</span></td>
          </tr>
          <template v-for="r in g.rows">
            <tr
              :key="r.orderTestId"
              :ref="'r-' + r.orderTestId"
              class="bg-row"
              :class="rowClass(r)"
              data-testid="benchGridRow"
              :data-test-code="r.testCode"
              @click="cur = r.orderTestId"
              @dblclick="startEdit(r)"
            >
              <td v-if="has('select')" class="text-center" @click.stop>
                <q-checkbox v-if="role === 'doctor'" dense size="xs" :value="!!reviewed[r.orderTestId]" :disable="!hasValue(r) || isClosed(r)" data-testid="benchReviewed" @input="$emit('review', r, $event)" />
                <q-checkbox v-else dense size="xs" :value="selected.includes(r.orderTestId)" @input="toggleSelect(r)" />
              </td>
              <td v-if="has('test')" class="bg-test">
                <q-icon :name="expanded[r.orderTestId] ? 'expand_more' : 'chevron_right'" size="16px" color="grey-6" class="cursor-pointer" @click.stop="toggleExpand(r)" />
                {{ r.testName || r.testCode }}<q-tooltip v-if="r.testName" :delay="600">{{ r.testCode }}</q-tooltip>
              </td>
              <td v-if="has('result')" class="text-right bg-res" @click.stop="cur = r.orderTestId">
                <div v-if="editingId === r.orderTestId" class="row no-wrap items-center justify-end">
                  <q-select
                    v-if="isDropdown(r)"
                    ref="editor"
                    v-model="editValue"
                    dense outlined options-dense hide-bottom-space
                    :options="dropdownOptions(r)"
                    style="min-width: 120px"
                    data-testid="benchInputDropdown"
                    @keydown.enter.prevent.stop="commit(r, 'enter')"
                    @keydown.tab.prevent.stop="commit(r, $event.shiftKey ? 'prev' : 'next')"
                    @keydown.esc.stop="cancelEdit"
                  />
                  <q-input
                    v-else
                    ref="editor"
                    v-model="editValue"
                    dense outlined hide-bottom-space
                    input-class="text-right"
                    :error="editError"
                    style="width: 104px"
                    data-testid="benchInput"
                    @input="editError = false"
                    @keydown.enter.prevent.stop="commit(r, 'enter')"
                    @keydown.tab.prevent.stop="commit(r, $event.shiftKey ? 'prev' : 'next')"
                    @keydown.up.prevent.stop="commit(r, 'up')"
                    @keydown.down.prevent.stop="commit(r, 'down')"
                    @keydown.esc.stop="cancelEdit"
                  />
                </div>
                <template v-else>
                  <span v-if="isCrit(r)" class="bg-crit-mark">✕</span>
                  <q-btn v-if="noticeAllowed(r)" flat dense round size="xs" icon="campaign" color="negative" class="q-mr-xs" data-testid="benchCriticalNotice" @click.stop="$emit('critical-notice', r)"><q-tooltip>{{ $tr('Записати сповіщення про критичне значення') }}</q-tooltip></q-btn>
                  <span :class="valueClass(r)" data-testid="benchValue">{{ display(r) }}</span>
                  <span v-if="arrow(r)" :class="valueClass(r)" class="q-ml-xs">{{ arrow(r) }}</span>
                  <q-icon v-if="r.resultSource === 'CORRECTED'" name="edit" size="13px" color="amber-9" class="q-ml-xs" data-testid="benchCorrectedMark"><q-tooltip>{{ $tr('Виправлено вручну · прилад: {0}', [dec(r.instrumentValue)]) }}</q-tooltip></q-icon>
                  <q-icon v-if="sourceIcon && r.resultSource" :name="r.resultSource === 'ANALYZER' ? 'precision_manufacturing' : 'keyboard'" size="13px" color="grey-6" class="q-ml-xs"><q-tooltip>{{ sourceLabel(r) }}</q-tooltip></q-icon>
                </template>
              </td>
              <td v-if="has('unit')" class="bg-muted">{{ r.unit | unit }}</td>
              <td v-if="has('norm')" class="bg-muted">{{ norm(r) }}</td>
              <td v-if="has('source')" :class="r.resultSource === 'CORRECTED' ? 'bg-src-corr' : 'bg-muted'" data-testid="benchSource">{{ sourceLabel(r) }}</td>
              <td v-if="has('prev')" class="text-right bg-muted">
                <template v-if="r.previousValue !== null && r.previousValue !== undefined">{{ dec(r.previousValue) }} <span class="bg-small">{{ r.previousAt | shortDate }}</span></template>
                <span v-if="r.deltaAlert" class="text-orange-9 text-weight-bold q-ml-xs">{{ r.deltaPercent | pct }}</span>
              </td>
              <td v-if="has('time')" class="bg-muted">{{ r.enteredAt | time }}</td>
              <td v-if="has('status')">
                <span class="bg-dot" :class="'bg-dot--' + statusTone(r)" />{{ statusLabel(r) }}
              </td>
              <td v-if="has('menu')" class="text-center" @click.stop>
                <q-btn flat dense round size="sm" icon="more_vert" color="grey-7" data-testid="benchRowMenu">
                  <q-menu auto-close>
                    <q-list dense style="min-width: 240px">
                      <q-item v-for="a in actions(r)" :key="a.key" clickable :disable="a.disabled" :data-testid="'benchAction-' + a.key" @click="a.run()">
                        <q-item-section>{{ a.label }}</q-item-section>
                        <q-item-section side><span class="bench-kbd">{{ a.kbd }}</span></q-item-section>
                      </q-item>
                    </q-list>
                  </q-menu>
                </q-btn>
              </td>
            </tr>
            <tr v-if="expanded[r.orderTestId]" :key="r.orderTestId + ':x'" class="bg-exp">
              <td :colspan="cols.length" class="q-pa-none"><result-row-details :row="r" /></td>
            </tr>
          </template>
        </template>
      </tbody>
    </table>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import ResultRowDetails from './ResultRowDetails.vue';
import { TEST_STATUS, flagMeta } from '../../utils/statuses';
import { referenceDisplay, formatNumber, parseDecimal, formatTime, formatDate } from '../../utils/format';
import { enterBlockReason, resultRulesContext } from '../../utils/resultRules';
import { hasRowValue } from '../../utils/worklistView';
import { benchKeyAction } from '../../utils/benchKeys';
import { canRecordCriticalNotice, canChangeAnalyzerInWork } from '../../utils/criticalNotice';

const CLOSED = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED'];
const CRIT = ['CRIT_LOW', 'CRIT_HIGH'];
const ATTN = ['LOW', 'HIGH', 'ABNORMAL'];

const COLS = {
  select: { width: 32 },
  test: { width: 240, label: _tr('Показник') },
  result: { width: 130, label: _tr('Результат'), align: 'right' },
  unit: { width: 80, label: _tr('Од.') },
  norm: { width: 100, label: _tr('Норма') },
  source: { width: 120, label: _tr('Джерело') },
  prev: { width: 120, label: _tr('Попереднє'), align: 'right' },
  time: { width: 64, label: _tr('Час') },
  status: { width: 150, label: _tr('Статус') },
  menu: { width: 40 }
};

/**
 * Таблиця показників направлення (рішення 4.4): розділювачі послуг, ручне введення в комірці,
 * виправлення значення приладу з причиною (W0A), розгортання рядка з історією.
 */
export default {
  name: 'OrderTestsGrid',
  components: { ResultRowDetails },
  filters: {
    time: v => (v ? formatTime(v) : ''),
    shortDate: v => (v ? formatDate(v).slice(0, 5) : '')
  },
  props: {
    tests: { type: Array, default: () => [] },
    role: { type: String, default: 'tech' },
    columns: { type: Array, default: () => Object.keys(COLS) },
    sourceIcon: { type: Boolean, default: false },
    order: { type: String, default: 'attention' },
    enterMoves: { type: String, default: 'nextEmpty' },
    reviewed: { type: Object, default: () => ({}) },
    selected: { type: Array, default: () => [] }
  },
  data () { return { cur: null, editingId: null, editValue: '', editError: false, saving: false, expanded: {} }; },
  computed: {
    rules () { return resultRulesContext(this.$store); },
    dict () { return this.$store.getters['dictionaries/items']('tests') || []; },
    cols () {
      return this.columns.map(n => ({ name: n, ...COLS[n], label: n === 'select' ? (this.role === 'doctor' ? '✓' : '') : n === 'status' && this.role === 'doctor' ? _tr('Статус') : (COLS[n].label || '') }));
    },
    groups () {
      const map = new Map();
      this.tests.forEach(r => {
        const key = r.profileName || r.labSectionName || '';
        let g = map.get(key);
        if (!g) { g = { key, name: key || _tr('Інші показники'), analyzer: null, rows: [] }; map.set(key, g); }
        if (!g.analyzer && r.analyzerName) g.analyzer = r.analyzerName;
        g.rows.push(r);
      });
      const list = Array.from(map.values());
      if (this.order === 'attention') {
        const rank = r => (CRIT.includes(r.flag) ? 0 : ATTN.includes(r.flag) ? 1 : 2);
        list.forEach(g => { g.rows = g.rows.map((r, i) => ({ r, i })).sort((a, b) => rank(a.r) - rank(b.r) || a.i - b.i).map(x => x.r); });
      }
      return list;
    },
    flat () { return this.groups.reduce((a, g) => a.concat(g.rows), []); }
  },
  watch: {
    tests () {
      if (this.cur && !this.tests.some(t => t.orderTestId === this.cur)) this.cur = null;
    }
  },
  methods: {
    has (n) { return this.columns.includes(n); },
    hasValue: hasRowValue,
    isClosed (r) { return CLOSED.includes(r.status); },
    isCrit (r) { return CRIT.includes(r.flag); },
    noticeAllowed (r) { return canRecordCriticalNotice(r, this.rules.rights); },
    dec (v) { return v === null || v === undefined || v === '' ? '—' : (isNaN(Number(v)) ? String(v) : formatNumber(v)); },
    display (r) { return r.valueMasked ? '•••' : (hasRowValue(r) ? this.dec(r.value) : ''); },
    arrow (r) { return r.flag === 'LOW' || r.flag === 'CRIT_LOW' ? '↓' : r.flag === 'HIGH' || r.flag === 'CRIT_HIGH' ? '↑' : ''; },
    valueClass (r) { return hasRowValue(r) ? flagMeta(r.flag || 'NONE').css + ' text-weight-bold' : ''; },
    norm (r) { return referenceDisplay(r) || ''; },
    sourceLabel (r) {
      if (r.isCalculated) return _tr('Розрахунок');
      if (r.resultSource === 'CORRECTED') return this.role === 'doctor' ? _tr('Прилад {0} → {1}', [this.dec(r.instrumentValue), this.dec(r.value)]) : _tr('Виправлено');
      if (r.resultSource === 'MANUAL') return _tr('Вручну');
      if (r.resultSource === 'ANALYZER') return (r.analyzerName || _tr('Прилад')) + (r.rerunCount > 0 ? ' · ' + _tr('повтор') : '');
      return '';
    },
    statusTone (r) {
      if (CLOSED.includes(r.status)) return 'ok';
      if (this.isCrit(r)) return 'crit';
      if (!hasRowValue(r)) return 'wait';
      return ATTN.includes(r.flag) ? 'attn' : 'res';
    },
    statusLabel (r) {
      if (this.isCrit(r) && !CLOSED.includes(r.status)) return _tr('Критичне');
      const st = TEST_STATUS[r.status];
      const base = st ? st.label : r.status;
      if (!CLOSED.includes(r.status) && hasRowValue(r) && ATTN.includes(r.flag)) return base + ' · ' + _tr('Увага');
      return base;
    },
    rowClass (r) {
      return { 'bg-row--cur': r.orderTestId === this.cur, 'bg-row--crit': this.isCrit(r), 'bg-row--closed': CLOSED.includes(r.status) };
    },
    testDef (r) { return this.dict.find(t => t.code === r.testCode) || null; },
    isReport (r) { return r.resultType === 'REPORT' || (!!this.testDef(r) && this.testDef(r).resultType === 'REPORT'); },
    isDropdown (r) { return r.resultType === 'DROPDOWN' || (!!this.testDef(r) && this.testDef(r).resultType === 'DROPDOWN'); },
    dropdownOptions (r) { return r.dropdownOptions || (this.testDef(r) && this.testDef(r).dropdownOptions) || [_tr('Позитивний'), _tr('Негативний'), _tr('Сумнівний')]; },
    toggleSelect (r) {
      const s = this.selected.includes(r.orderTestId) ? this.selected.filter(x => x !== r.orderTestId) : this.selected.concat([r.orderTestId]);
      this.$emit('update:selected', s);
    },
    toggleExpand (r, on) { this.$set(this.expanded, r.orderTestId, on === undefined ? !this.expanded[r.orderTestId] : on); },
    actions (r) {
      const tech = this.role !== 'doctor';
      const enter = this.enterReason(r);
      const list = [];
      if (tech) list.push({ key: 'edit', label: hasRowValue(r) ? _tr('Виправити значення') : _tr('Ввести значення'), kbd: 'Enter', disabled: !!enter, run: () => this.startEdit(r) });
      list.push({ key: 'history', label: _tr('Історія показника'), kbd: 'Alt+H', run: () => this.toggleExpand(r, true) });
      if (tech) list.push({ key: 'rerun', label: _tr('Повтор'), kbd: 'Alt+R', disabled: CLOSED.includes(r.status), run: () => this.$emit('rerun', r) });
      if (!tech) list.push({ key: 'verify', label: _tr('Верифікувати показник'), kbd: 'F9', disabled: !hasRowValue(r) || CLOSED.includes(r.status), run: () => this.$emit('verify-row', r) });
      if (tech) list.push({ key: 'delete', label: _tr('Видалити результат'), kbd: 'Delete', disabled: !hasRowValue(r) || CLOSED.includes(r.status), run: () => this.$emit('delete', r) });
      if (this.noticeAllowed(r)) list.push({ key: 'criticalNotice', label: _tr('Записати сповіщення про критичне значення'), kbd: '', run: () => this.$emit('critical-notice', r) });
      if (canChangeAnalyzerInWork(r, this.rules.rights)) list.push({ key: 'changeAnalyzer', label: _tr('Змінити прилад'), kbd: '', run: () => this.$emit('change-analyzer', r) });
      list.push({ key: 'order', label: _tr('Картка направлення'), kbd: 'Ctrl+O', run: () => this.$emit('open-order', r) });
      return list;
    },
    enterReason (r) {
      if (CLOSED.includes(r.status)) return _tr('Результат верифіковано або відхилено. Для зміни поверніть його в роботу в картці направлення');
      return enterBlockReason(r, this.rules.rights);
    },
    curRow () { return this.flat.find(r => r.orderTestId === this.cur) || null; },
    /** Курсор на перший показник без результату (лаборант) або перший непереглянутий (лікар) */
    focusFirst () {
      const target = this.role === 'doctor'
        ? this.flat.find(r => hasRowValue(r) && !CLOSED.includes(r.status) && !this.reviewed[r.orderTestId])
        : this.flat.find(r => !hasRowValue(r) && !this.enterReason(r));
      const row = target || this.flat[0];
      if (!row) return;
      this.cur = row.orderTestId;
      this.$el.focus();
      if (this.role !== 'doctor' && target) this.startEdit(target);
      else this.scrollTo(row);
    },
    scrollTo (r) {
      this.$nextTick(() => {
        const ref = this.$refs['r-' + r.orderTestId];
        const el = Array.isArray(ref) ? ref[0] : ref;
        if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' });
      });
    },
    startEdit (r, firstChar) {
      if (this.role === 'doctor') return;
      const reason = this.enterReason(r);
      if (reason) { this.$q.notify({ type: 'warning', message: reason, timeout: 4000 }); return; }
      if (this.isReport(r)) { this.$emit('edit-report', r); return; }
      this.cur = r.orderTestId;
      this.editingId = r.orderTestId;
      this.editError = false;
      this.editValue = firstChar !== undefined ? firstChar : (r.valueMasked || !hasRowValue(r) ? '' : (isNaN(Number(r.value)) ? r.value : String(r.value).replace('.', ',')));
      this.$emit('zone', 'input');
      this.scrollTo(r);
      this.$nextTick(() => {
        const ed = Array.isArray(this.$refs.editor) ? this.$refs.editor[0] : this.$refs.editor;
        if (!ed) return;
        ed.focus();
        const input = ed.$el && ed.$el.querySelector('input');
        if (input && firstChar === undefined && input.select) input.select();
      });
    },
    cancelEdit () {
      this.editingId = null; this.editValue = '';
      this.$emit('zone', 'grid');
      this.$nextTick(() => this.$el.focus());
    },
    body (r) {
      const v = this.editValue;
      if (this.isDropdown(r) || r.resultType === 'TEXT') return { stringValue: String(v) };
      const n = parseDecimal(v);
      return n === null ? { stringValue: String(v) } : { numericValue: n };
    },
    async commit (r, move) {
      if (this.saving) return;
      const empty = this.editValue === null || this.editValue === undefined || String(this.editValue).trim() === '';
      if (empty) {
        if (move === 'enter') { this.cancelEdit(); return; }
        this.editingId = null; this.moveFrom(r, move); return;
      }
      const original = hasRowValue(r) ? String(r.value).replace('.', ',') : '';
      if (String(this.editValue).trim() === original) { this.editingId = null; this.moveFrom(r, move); return; }
      const body = this.body(r);
      this.saving = true;
      try {
        const res = await this.save(r, body);
        if (!res) return;
        this.editingId = null;
        this.$emit('saved', r, res);
        this.$nextTick(() => this.moveFrom(r, move));
      } finally { this.saving = false; }
    },
    async save (r, body) {
      try {
        const res = await this.$api.saveResult(r.orderTestId, body);
        (res && res.warnings ? res.warnings : []).forEach(m => this.$q.notify({ type: 'warning', message: m, timeout: 6000 }));
        return res;
      } catch (e) {
        if (e && e.cancelled) return null; // користувач не вказав причину виправлення — значення лишається в полі
        this.editError = true;
        // значення поза фізіологічними межами — підтвердження з коментарем
        if (e.response && e.response.status === 400 && e.response.data && e.response.data.errors && e.response.data.errors.comment) {
          const comment = await new Promise(resolve => {
            this.$q.dialog({ title: _tr('Значення неправдоподібне'), message: (e.userMessage || '') + '. ' + _tr('Підтвердіть коментарем або виправте значення.'), prompt: { model: '', type: 'text', isValid: v => v.trim().length >= 3 }, cancel: true, persistent: true })
              .onOk(c => resolve(c)).onCancel(() => resolve(null));
          });
          if (!comment) return null;
          return this.save(r, { ...body, comment });
        }
        this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти результат'), timeout: 5000 });
        return null;
      }
    },
    moveFrom (r, move) {
      const list = this.flat;
      const i = list.findIndex(x => x.orderTestId === r.orderTestId);
      let next = null;
      if (move === 'enter' && this.enterMoves === 'nextEmpty') next = list.slice(i + 1).find(x => !hasRowValue(x) && !this.enterReason(x));
      else if (move === 'enter' || move === 'next' || move === 'down') next = list[i + 1];
      else if (move === 'prev' || move === 'up') next = list[i - 1];
      if (next && (move === 'enter' || move === 'next' || move === 'prev') && !this.enterReason(next)) { this.startEdit(next); return; }
      if (next) this.cur = next.orderTestId;
      if (next && (move === 'up' || move === 'down') && !this.enterReason(next)) { this.startEdit(next); return; }
      this.$emit('zone', 'grid');
      this.$el.focus();
      if (!next && move === 'enter') this.$emit('order-filled');
    },
    onKey (e) {
      if (this.editingId) return;
      const action = benchKeyAction(e, 'grid', this.role);
      if (!action) return;
      const r = this.curRow();
      const list = this.flat;
      const i = r ? list.indexOf(r) : -1;
      const handled = () => { e.preventDefault(); e.stopPropagation(); };
      switch (action) {
        case 'rowDown': handled(); if (list[i + 1]) { this.cur = list[i + 1].orderTestId; this.scrollTo(list[i + 1]); } else if (i < 0 && list[0]) this.cur = list[0].orderTestId; break;
        case 'rowUp': handled(); if (i > 0) { this.cur = list[i - 1].orderTestId; this.scrollTo(list[i - 1]); } break;
        case 'expand': handled(); if (r) this.toggleExpand(r, true); break;
        case 'collapse': handled(); if (r && this.expanded[r.orderTestId]) this.toggleExpand(r, false); else this.$emit('to-queue'); break;
        case 'edit': handled(); if (r) this.startEdit(r); break;
        case 'typeStart': handled(); if (r) this.startEdit(r, e.key === '.' ? ',' : e.key); break;
        case 'escape': handled(); if (r && this.expanded[r.orderTestId]) this.toggleExpand(r, false); else this.$emit('to-queue'); break;
        case 'select': handled(); if (r) this.toggleSelect(r); break;
        case 'review': handled(); if (r && hasRowValue(r) && !CLOSED.includes(r.status)) this.$emit('review', r, !this.reviewed[r.orderTestId]); break;
        case 'verifyRow': handled(); if (r) this.$emit('verify-row', r); break;
        case 'history': handled(); if (r) this.toggleExpand(r, true); break;
        case 'rerun': handled(); if (r) this.$emit('rerun', r); break;
        case 'delete': handled(); if (r && hasRowValue(r)) this.$emit('delete', r); break;
        case 'openOrder': handled(); if (r) this.$emit('open-order', r); break;
        case 'nextUnreviewed': {
          handled();
          const n = list.slice(i + 1).concat(list.slice(0, i + 1)).find(x => hasRowValue(x) && !CLOSED.includes(x.status) && !this.reviewed[x.orderTestId]);
          if (n) { this.cur = n.orderTestId; this.scrollTo(n); }
          break;
        }
        default: break;
      }
    }
  }
};
</script>

<style>
.bg-wrap { overflow: auto; height: 100%; outline: none; }
.bg-t { border-collapse: collapse; width: 100%; table-layout: fixed; font-size: 13px; }
.bg-t th { position: sticky; top: 0; z-index: 2; background: #f8fafc; font-weight: 600; font-size: 12px; color: #4b5563; text-align: left; height: 28px; padding: 0 8px; border-bottom: 1px solid #e3e8ef; white-space: nowrap; overflow: hidden; }
.bg-t td { height: 30px; padding: 0 8px; border-bottom: 1px solid #eef1f5; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.bg-row { cursor: default; }
.bg-row:hover td { background: #fafcff; }
.bg-row--cur td { background: #f3f7fc !important; }
.bg-row--cur td:first-child { box-shadow: inset 3px 0 0 #2f6bb3; }
.bg-row--crit td:first-child { box-shadow: inset 3px 0 0 #c62828; }
.bg-row--crit td { background: #fdecec; }
.bg-row--closed td { color: #6b7280; }
.bg-sub td { height: 26px; background: #f6f8fb; font-size: 12px; color: #3d4a5a; font-weight: 600; border-bottom: 1px solid #e3e8ef; }
.bg-sub-m { font-weight: 400; color: #6b7280; }
.bg-test { overflow: hidden; text-overflow: ellipsis; }
.bg-res { overflow: visible !important; }
.bg-res .q-field--dense .q-field__control { height: 26px; min-height: 26px; }
.bg-res .q-field--dense .q-field__native { padding: 0; min-height: 26px; }
.bg-muted { color: #6b7280; }
.bg-small { font-size: 11px; color: #9aa3af; }
.bg-src-corr { color: #a86400; font-weight: 600; }
.bg-crit-mark { color: #c62828; font-weight: 700; margin-right: 4px; }
.bg-dot { display: inline-block; width: 7px; height: 7px; border-radius: 50%; margin-right: 6px; vertical-align: middle; background: #9aa3af; }
.bg-dot--ok { background: #2e7d32; }
.bg-dot--crit { background: #c62828; }
.bg-dot--attn { background: #e6a23c; }
.bg-dot--res { background: #2f6bb3; }
.bg-dot--wait { background: #c5ccd6; }
.bg-exp td { white-space: normal; height: auto; }
</style>
