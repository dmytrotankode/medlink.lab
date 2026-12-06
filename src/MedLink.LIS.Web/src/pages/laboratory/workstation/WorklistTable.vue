<template>
  <q-table
    ref="table"
    :data="displayRows"
    :columns="tableColumns"
    row-key="orderTestId"
    dense
    flat
    virtual-scroll
    :virtual-scroll-sticky-size-start="28"
    :virtual-scroll-item-size="50"
    :pagination="{ rowsPerPage: 0 }"
    :rows-per-page-options="[0]"
    hide-pagination
    :loading="loading"
    :selected.sync="selectedProxy"
    selection="multiple"
    :style="{ height: height }"
    class="worklist-table sticky-header"
    :no-data-label="$tr('Рядків робочого листа немає')"
    data-testid="worklistTable"
  >
    <template v-slot:body="props">
      <!-- Режим «По направленнях»: заголовок групи — направлення, під ним його показники -->
      <q-tr v-if="props.row._group" :key="props.row.orderTestId" class="wl-group-row" data-guide-id="workstation-group" :data-testid="`wl-group-${props.row.group.orderNumber || 'none'}`">
        <q-td :colspan="tableColumns.length + 1" class="cursor-pointer wl-group-cell" @click="toggleGroup(props.row.group)">
          <!-- sticky: заголовок завжди у видимій частині таблиці, кнопки групи не йдуть за правий край -->
          <div class="row items-center no-wrap q-gutter-x-sm wl-group-inner" :style="viewWidth ? { width: viewWidth + 'px' } : null">
            <q-icon :name="isOpen(props.row.group) ? 'expand_more' : 'chevron_right'" size="20px" color="grey-8" />
            <q-checkbox dense :value="groupSelectState(props.row.group)" toggle-indeterminate @click.native.stop @input="toggleGroupSelection(props.row.group)"><q-tooltip>{{ $tr('Вибрати всі показники направлення') }}</q-tooltip></q-checkbox>
            <a href="#" class="text-primary text-weight-bold mono" @click.prevent.stop="$emit('open-order', props.row.group.rows[0])">{{ props.row.group.orderNumber || $tr('Без направлення') }}</a>
            <cito-countdown v-if="props.row.group.isCito" :due-at="groupCito(props.row.group).citoDueAt" :overdue="groupCito(props.row.group).citoOverdue" />
            <span class="text-weight-medium ellipsis" style="max-width: 260px; min-width: 60px">{{ props.row.group.patientName }}</span>
            <span class="text-caption text-grey-7">{{ props.row.group.patientAgeGender }}</span>
            <q-chip dense outline color="primary" icon="science" class="q-ma-none" data-testid="groupProgress">{{ $tr('Результатів {0} з {1}', [props.row.group.resulted, props.row.group.rows.length]) }}</q-chip>
            <q-chip v-if="props.row.group.verified" dense outline color="green-8" icon="verified" class="q-ma-none">{{ $tr('Верифіковано {0}', [props.row.group.verified]) }}</q-chip>
            <q-chip v-if="props.row.group.critical" dense color="negative" text-color="white" icon="warning" class="q-ma-none">{{ $tr('Критичні {0}', [props.row.group.critical]) }}</q-chip>
            <q-space />
            <span class="inline-block" @click.stop>
              <q-btn flat dense size="sm" color="primary" icon="keyboard" :label="$tr('Ввести по черзі')" :disable="!firstEditable(props.row.group)" data-testid="groupEnter" @click="startEdit(firstEditable(props.row.group))" />
              <q-tooltip>{{ firstEditable(props.row.group) ? $tr('Введення показників цього направлення по черзі: Enter — зберегти, Tab — наступний') : $tr('Немає показників, що очікують результату') }}</q-tooltip>
            </span>
            <q-btn flat dense size="sm" color="grey-8" icon="open_in_new" :label="$tr('Картка')" @click.stop="$emit('open-order', props.row.group.rows[0])"><q-tooltip>{{ $tr('Картка направлення, вкладка «Показники»') }}</q-tooltip></q-btn>
          </div>
        </q-td>
      </q-tr>
      <q-tr v-else data-guide-id="workstation-row"
        :props="props"
        :class="rowClass(props.row)"
        class="cursor-pointer"
        :data-testid="`wl-row-${props.row.testCode}`"
        @click="$emit('select', props.row)"
        @dblclick="startEdit(props.row)"
      >
        <q-td auto-width><q-checkbox data-guide-id="workstation-row-check" v-model="props.selected" dense /></q-td>
        <q-td key="barcode" :props="props">
          <span class="mono text-weight-bold">{{ props.row.barcode }}</span>
          <cito-countdown v-if="props.row.isCito" :due-at="props.row.citoDueAt" :overdue="props.row.citoOverdue" class="q-ml-xs" />
          <q-icon v-if="props.row.isColdChainViolated" name="ac_unit" color="light-blue-8" size="16px" class="q-ml-xs" data-testid="coldChainMark"><q-tooltip>{{ (props.row.sampleWarnings || []).join('; ') || $tr('Порушення холодового ланцюга') }}</q-tooltip></q-icon>
        </q-td>
        <q-td key="orderNumber" :props="props">
          <a data-guide-id="workstation-row-order-link" href="#" class="text-primary" @click.prevent.stop="$emit('open-order', props.row)">{{ props.row.orderNumber }}</a>
        </q-td>
        <q-td key="journalNumber" :props="props">
          <span class="mono">{{ props.row.journalNumber || '—' }}</span>
          <div v-if="props.row.labSectionName" class="text-caption text-grey-6">{{ props.row.labSectionName }}</div>
        </q-td>
        <q-td key="patient" :props="props">
          <div class="ellipsis" style="max-width: 180px">{{ props.row.patientName }}</div>
          <div class="text-caption text-grey-7">{{ props.row.patientAgeGender }}</div>
        </q-td>
        <q-td key="analyzer" :props="props">
          <span>{{ props.row.analyzerName || $tr('ручне') }}</span>
          <q-badge v-if="props.row.isLockedOut" color="purple-6" class="q-ml-xs"><q-icon name="lock" size="10px" /></q-badge>
        </q-td>
        <q-td key="test" :props="props">
          <span class="text-weight-bold">{{ props.row.testName || props.row.testCode }}<q-tooltip v-if="props.row.testName">{{ props.row.testCode }}</q-tooltip></span>
          <q-icon v-if="props.row.isConfidential" name="lock" color="purple-9" size="xs" class="q-ml-xs" data-testid="confidentialIcon"><q-tooltip>{{ $tr('Конфіденційне дослідження{0}', [props.row.valueMasked ? $tr(': значення доступне лише з правом перегляду конфіденційних результатів') : '']) }}</q-tooltip></q-icon>
        </q-td>
        <q-td key="value" :props="props" class="text-right value-cell" @click.stop>
          <div v-if="editingId === props.row.orderTestId" class="row no-wrap items-center justify-end">
            <q-select
              v-if="isDropdown(props.row)"
              :ref="'edit-' + props.row.orderTestId"
              v-model="editValue"
              dense outlined options-dense
              :options="dropdownOptions(props.row)"
              style="min-width: 150px"
              data-testid="inlineDropdown"
              @keydown.enter.prevent="commitEdit(props.row)"
              @keydown.esc="cancelEdit"
            />
            <q-input
              v-else
              :ref="'edit-' + props.row.orderTestId"
              v-model="editValue"
              dense outlined
              input-class="text-right"
              style="width: 120px"
              data-testid="inlineInput"
              @keydown.enter.prevent="commitEdit(props.row)"
              @keydown.esc="cancelEdit"
              @keydown.tab.prevent="commitEdit(props.row, true)"
            />
            <q-btn flat dense round size="sm" icon="check" color="positive" :loading="saving" @click="commitEdit(props.row)" />
            <q-btn flat dense round size="sm" icon="close" color="grey-7" @click="cancelEdit" />
          </div>
          <div v-else @dblclick.stop="startEdit(props.row)">
            <span :class="valueClass(props.row)">{{ displayValue(props.row) }}</span>
            <span class="text-caption text-grey-7 q-ml-xs">{{ props.row.unit | unit }}</span>
            <corrected-badge v-if="props.row.resultSource === 'CORRECTED'" :instrument-value="props.row.instrumentValue" />
            <q-badge v-if="props.row.isCalculated" outline color="indigo-6" class="q-ml-xs" :label="$tr('розрах.')" data-testid="badge-calc"><q-tooltip>{{ $tr('Обчислено за формулою: {0}', [props.row.formula]) }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.dilutionFactor > 1" outline color="deep-purple-6" class="q-ml-xs" :label="'1:' + props.row.dilutionFactor" data-testid="badge-dilution"><q-tooltip>{{ $tr('Зразок розведено 1:{0}; результат перераховано на вихідний зразок', [props.row.dilutionFactor]) }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.groupCode && props.row.groupName" outline color="blue-grey-6" class="q-ml-xs" :label="props.row.groupName" data-testid="badge-group"><q-tooltip>{{ $tr('Підпоказник групи {0}', [props.row.groupName]) }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.methodName" outline color="teal-6" class="q-ml-xs" :label="props.row.methodName" data-testid="badge-method"><q-tooltip>{{ $tr('Методика результату') }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.rerunCount > 0 && !props.row.isCalculated" outline color="purple-6" class="q-ml-xs" :label="$tr('повтор')" data-testid="badge-rerun"><q-tooltip>{{ $tr('Повторів: {0}. Усі вимірювання збережено в історії', [props.row.rerunCount]) }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.status === 'RERUN' && props.row.plannedDilution > 1" color="deep-purple-6" class="q-ml-xs" :label="$tr('повтор з розведенням 1:') + props.row.plannedDilution" />
            <q-badge v-if="props.row.outOfLinearity" color="orange-8" class="q-ml-xs" :label="$tr('поза лінійністю')"><q-tooltip>{{ $tr('Значення вийшло за лінійний діапазон приладу') }}</q-tooltip></q-badge>
          </div>
        </q-td>
        <q-td key="reference" :props="props">{{ referenceDisplay(props.row) || '—' }}</q-td>
        <q-td key="flag" :props="props" class="text-center"><flag-marker :flag="props.row.flag || 'NONE'" /></q-td>
        <q-td key="delta" :props="props" class="text-right">
          <span :class="props.row.deltaAlert ? 'text-orange-9 text-weight-bold' : 'text-grey-8'">{{ props.row.deltaPercent | pct }}</span>
          <q-icon v-if="props.row.deltaAlert" name="trending_up" color="orange-9" size="14px"><q-tooltip>{{ $tr('Delta-check: попереднє {0} ({1})', [_f('num')(props.row.previousValue), _f('datetime')(props.row.previousAt)]) }}</q-tooltip></q-icon>
        </q-td>
        <q-td key="status" :props="props"><status-chip :value="props.row.status" type="test" /><q-icon v-if="props.row.isOverdue" name="schedule" color="negative" size="16px" class="q-ml-xs" data-testid="rowOverdue"><q-tooltip>{{ $tr('Прострочено: норма часу {0} год від прийому', [props.row.turnaroundHours]) }}</q-tooltip></q-icon></q-td>
        <q-td data-guide-id="workstation-row-actions" key="actions" :props="props" class="text-right no-wrap" @click.stop>
          <span v-for="a in rowActions(props.row)" :key="a.key" class="inline-block">
            <q-btn flat dense round size="sm" :icon="a.icon" :color="a.color" :disable="a.disabled" :aria-label="a.label" :data-testid="`row-${a.key}`" :to="a.to" @click="a.handler && a.handler()" />
            <q-tooltip>{{ a.disabled && a.reason ? a.reason : a.label }}</q-tooltip>
          </span>
        </q-td>
      </q-tr>
    </template>
  </q-table>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { flagMeta } from '../../../utils/statuses';
import { referenceDisplay, formatNumber, parseDecimal } from '../../../utils/format';
import { groupRowsByOrder, firstEditableRow, nextEmptyRow } from '../../../utils/worklistView';
import CitoCountdown from '../../../components/cito/CitoCountdown.vue';
import CorrectedBadge from '../../../components/results/CorrectedBadge.vue';
import { enterBlockReason, verifyBlockReason, rightBlockReason, resultRulesContext, RERUN_OPERATION, REJECT_OPERATION, DELETE_OPERATION } from '../../../utils/resultRules';

const CLOSED = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED'];
const CLOSED_REASON = _tr('Результат верифіковано або відхилено. Для зміни поверніть його в роботу в картці направлення');

export default {
  name: 'WorklistTable',
  components: { CitoCountdown, CorrectedBadge },
  props: {
    rows: { type: Array, default: () => [] },
    loading: { type: Boolean, default: false },
    selected: { type: Array, default: () => [] },
    selectedId: { type: String, default: null },
    height: { type: String, default: '52vh' },
    /** Режим «По направленнях»: рядки згруповано за направленням (заголовок: пацієнт, терміновість, готовність) */
    groupByOrder: { type: Boolean, default: false }
  },
  data () {
    return {
      editingId: null,
      editValue: '',
      saving: false,
      opened: {}, // явний вибір користувача: ключ групи → розгорнуто (true) / згорнуто (false)
      viewWidth: 0,
      columns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left', sortable: true },
        { name: 'orderNumber', label: _tr('№ замовл.'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'journalNumber', label: _tr('№ журналу'), field: 'journalNumber', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left', sortable: true },
        { name: 'analyzer', label: _tr('Аналізатор'), field: 'analyzerName', align: 'left', sortable: true },
        { name: 'test', label: _tr('Тест'), field: 'testCode', align: 'left', sortable: true },
        { name: 'value', label: _tr('Результат'), field: 'value', align: 'right', sortable: true },
        { name: 'reference', label: _tr('Норма'), align: 'left' },
        { name: 'flag', label: _tr('Прапорець'), field: 'flag', align: 'center', sortable: true },
        { name: 'delta', label: 'Δ%', field: 'deltaPercent', align: 'right', sortable: true },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left', sortable: true },
        { name: 'actions', label: _tr('Дії'), align: 'right' }
      ]
    };
  },
  computed: {
    selectedProxy: {
      get () { return this.selected; },
      // заголовки груп не вибираються
      set (v) { this.$emit('update:selected', (v || []).filter(r => !r._group)); }
    },
    tests () { return this.$store.getters['dictionaries/items']('tests'); },
    rules () { return resultRulesContext(this.$store); },
    groups () { return this.groupByOrder ? groupRowsByOrder(this.rows) : []; },
    /** Рядки таблиці: у режимі груп — заголовок направлення + його показники (згорнута група — лише заголовок) */
    displayRows () {
      if (!this.groupByOrder) return this.rows;
      const out = [];
      this.groups.forEach(g => {
        out.push({ _group: true, orderTestId: `grp:${g.key}`, group: g });
        if (this.isOpen(g)) out.push(...g.rows);
      });
      return out;
    },
    /** Порядок переходу Tab: як на екрані */
    dataRows () { return this.groupByOrder ? this.groups.reduce((a, g) => a.concat(g.rows), []) : this.rows; },
    /** У режимі «По направленнях» № направлення — у заголовку групи; сортування колонками вимкнено, щоб не розірвати групи */
    /** У режимі груп пацієнт і № направлення — у заголовку групи, тому колонки не дублюються */
    tableColumns () { return this.groupByOrder ? this.columns.filter(c => c.name !== 'orderNumber' && c.name !== 'patient').map(c => ({ ...c, sortable: false })) : this.columns; },
    /** Група вибраного рядка: розгорнута завжди, решта — згорнуті, доки користувач їх не відкрив */
    selectedGroupKey () {
      const r = this.rows.find(x => x.orderTestId === this.selectedId);
      return r ? this.groupKey(r) : null;
    }
  },
  mounted () {
    this.measure();
    window.addEventListener('resize', this.measure);
  },
  beforeDestroy () { window.removeEventListener('resize', this.measure); },
  methods: {
    /** Строк CITO направлення в рядку групи — з першого рядка, що його має */
    groupCito (group) { return (group.rows || []).find(r => r.citoDueAt) || {}; },
    referenceDisplay,
    rowActions (row) {
      const { rights, roles, clinic } = this.rules;
      const enterReason = CLOSED.includes(row.status) ? CLOSED_REASON : enterBlockReason(row, rights);
      const verifyRight = verifyBlockReason(rights, roles, clinic);
      const verifyState = ['RESULTED', 'NEEDS_REVIEW'].includes(row.status) ? '' : _tr('Верифікувати можна показник зі статусом «Є результат» або «Очікує лікаря»');
      const rerunReason = rightBlockReason(rights, RERUN_OPERATION);
      const rejectReason = rightBlockReason(rights, REJECT_OPERATION);
      const delRight = rightBlockReason(rights, DELETE_OPERATION);
      const delState = (row.resultId || (row.value !== undefined && row.value !== null)) ? '' : _tr('Результату ще немає');
      return [
        { key: 'edit', icon: 'edit_note', color: 'primary', label: _tr('Ввести результат (Enter — зберегти, Esc — скасувати)'), disabled: !!enterReason, reason: enterReason, handler: () => this.startEdit(row) },
        { key: 'verify', icon: 'how_to_reg', color: 'green-8', label: _tr('Верифікувати'), disabled: !!(verifyRight || verifyState), reason: verifyRight || verifyState, handler: () => this.$emit('verify', row) },
        { key: 'rerun', icon: 'replay', color: 'purple-6', label: _tr('Повтор'), disabled: !!rerunReason, reason: rerunReason, handler: () => this.$emit('rerun', row) },
        { key: 'reject', icon: 'block', color: 'negative', label: _tr('Відхилити'), disabled: !!rejectReason, reason: rejectReason, handler: () => this.$emit('reject', row) },
        { key: 'delete', icon: 'delete', color: 'grey-7', label: _tr('Видалити результат'), disabled: !!(delRight || delState), reason: delRight || delState, handler: () => this.$emit('delete', row) },
        { key: 'sample', icon: 'biotech', color: 'teal-7', label: _tr('Обробка зразка'), disabled: !row.barcode, reason: _tr('У показника немає штрихкоду проби'), to: row.barcode ? { name: 'lab-sample-processing', params: { barcode: row.barcode } } : undefined }
      ];
    },
    groupKey (row) { return row.orderId || `none:${row.orderNumber || ''}`; },
    isOpen (g) { return this.opened[g.key] !== undefined ? this.opened[g.key] : g.key === this.selectedGroupKey; },
    toggleGroup (g) { this.$set(this.opened, g.key, !this.isOpen(g)); },
    /** Ширина видимої частини таблиці — для заголовка групи */
    measure () {
      const el = this.$el && this.$el.querySelector ? this.$el.querySelector('.q-table__middle') : null;
      this.viewWidth = el ? Math.max(el.clientWidth - 24, 0) : 0;
    },
    groupSelectState (g) {
      const ids = new Set(this.selected.map(r => r.orderTestId));
      const n = g.rows.filter(r => ids.has(r.orderTestId)).length;
      return n === 0 ? false : (n === g.rows.length ? true : null);
    },
    toggleGroupSelection (g) {
      const ids = new Set(g.rows.map(r => r.orderTestId));
      const rest = this.selected.filter(r => !ids.has(r.orderTestId));
      this.$emit('update:selected', this.groupSelectState(g) === true ? rest : rest.concat(g.rows));
    },
    /** Перший показник групи, що чекає результату й доступний для введення */
    firstEditable (g) { return firstEditableRow(g, r => enterBlockReason(r, this.rules.rights)); },
    rowClass (row) {
      const cls = [];
      if (row.orderTestId === this.selectedId) cls.push('row-selected');
      if (row.flag === 'CRIT_LOW' || row.flag === 'CRIT_HIGH') cls.push('bg-red-1');
      else if (row.status === 'VERIFIED' || row.status === 'AUTO_VERIFIED') cls.push('row-status--closed');
      else if (row.status === 'REJECTED') cls.push('row-status--rejected');
      if (row.isCito) cls.push('row-status--cito');
      if (row.isOverdue) cls.push('row-status--overdue');
      return cls.join(' ');
    },
    testDef (row) { return this.tests.find(t => t.code === row.testCode) || null; },
    isReport (row) { return row.resultType === 'REPORT' || (!!this.testDef(row) && this.testDef(row).resultType === 'REPORT'); },
    isDropdown (row) { return row.resultType === 'DROPDOWN' || (this.testDef(row) && this.testDef(row).resultType === 'DROPDOWN'); },
    dropdownOptions (row) { return row.dropdownOptions || (this.testDef(row) && this.testDef(row).dropdownOptions) || [_tr('Позитивний'), _tr('Негативний'), _tr('Сумнівний')]; },
    valueClass (row) { return (row.value === null || row.value === undefined || row.value === '') ? 'val-empty' : flagMeta(row.flag || 'NONE').css + ' text-weight-bold'; },
    displayValue (row) {
      const v = row.value;
      if (v === null || v === undefined || v === '') return '—';
      return isNaN(Number(v)) ? v : formatNumber(v);
    },
    startEdit (row) {
      if (CLOSED.includes(row.status)) {
        this.$q.notify({ type: 'info', message: CLOSED_REASON });
        return;
      }
      const reason = enterBlockReason(row, this.rules.rights);
      if (reason) {
        this.$emit('select', row);
        this.$q.notify({ type: 'warning', message: reason, timeout: 5000 });
        return;
      }
      if (this.groupByOrder) this.$set(this.opened, this.groupKey(row), true);
      // протокол (цитологія, патогістологія) — у діалозі з багаторядковими полями, а не в однорядковій комірці
      if (this.isReport(row)) { this.editingId = null; this.$emit('select', row); this.$emit('edit-report', row); return; }
      this.editingId = row.orderTestId;
      this.editValue = row.valueMasked || row.value === null || row.value === undefined ? '' : (isNaN(Number(row.value)) ? row.value : String(row.value).replace('.', ','));
      this.$emit('select', row);
      this.$nextTick(() => {
        const ref = this.$refs['edit-' + row.orderTestId];
        const el = Array.isArray(ref) ? ref[0] : ref;
        if (el && el.focus) el.focus();
        if (el && el.select) el.select();
      });
    },
    cancelEdit () { this.editingId = null; this.editValue = ''; },
    async commitEdit (row, moveNext) {
      const body = {};
      if (this.isDropdown(row) || (row.resultType === 'TEXT')) {
        if (!this.editValue) return;
        body.stringValue = this.editValue;
      } else {
        const n = parseDecimal(this.editValue);
        if (n === null) {
          if (!this.editValue) return;
          body.stringValue = this.editValue; // текстовий результат
        } else body.numericValue = n;
      }
      this.saving = true;
      try {
        const res = await this.$api.saveResult(row.orderTestId, body);
        (res && res.warnings ? res.warnings : []).forEach(m => this.$q.notify({ type: 'warning', message: m, timeout: 8000 }));
        this.$emit('saved', { row, result: res });
        this.editingId = null;
        if (moveNext) {
          const next = nextEmptyRow(this.dataRows, row.orderTestId, r => enterBlockReason(r, this.rules.rights));
          if (next) this.startEdit(next);
        }
      } catch (e) {
        this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти результат'), timeout: 4000 });
      } finally {
        this.saving = false;
      }
    },
    /** Викликається батьком: Enter на вибраному рядку */
    editSelected () {
      const row = this.rows.find(r => r.orderTestId === this.selectedId);
      if (row) this.startEdit(row);
    }
  }
};
</script>

<style lang="stylus">
.worklist-table
  .q-table__top, .q-table__bottom, thead tr:first-child th
    background-color #f8fafc
  thead tr th
    position sticky
    z-index 1
  thead tr:first-child th
    top 0
  &.q-table--loading thead tr:last-child th
    top 28px
  .value-cell
    min-width 150px
  tr.row-status--overdue td
    border-left 3px solid #c10015
  // заголовок групи «По направленнях»
  tr.wl-group-row td
    padding-left 0
    padding-right 0
    background-color #eef3f8
    border-top 2px solid #c9d6e3
    padding-top 4px
    padding-bottom 4px
  .wl-group-inner
    position sticky
    left 0
    padding-left 8px
    padding-right 8px
    box-sizing border-box
</style>
