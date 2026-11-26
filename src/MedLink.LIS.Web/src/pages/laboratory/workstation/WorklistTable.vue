<template>
  <q-table
    ref="table"
    :data="rows"
    :columns="columns"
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
    no-data-label="Рядків робочого листа немає"
    data-testid="worklistTable"
  >
    <template v-slot:body="props">
      <q-tr data-guide-id="workstation-row"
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
          <q-badge v-if="props.row.isCito" color="deep-orange-6" label="CITO" class="q-ml-xs" />
        </q-td>
        <q-td key="orderNumber" :props="props">
          <a data-guide-id="workstation-row-order-link" href="#" class="text-primary" @click.prevent.stop="$emit('open-order', props.row)">{{ props.row.orderNumber }}</a>
        </q-td>
        <q-td key="journalNumber" :props="props">
          <span class="mono">{{ props.row.journalNumber || '—' }}</span>
          <div v-if="props.row.sectionName" class="text-caption text-grey-6">{{ props.row.sectionName }}</div>
        </q-td>
        <q-td key="patient" :props="props">
          <div class="ellipsis" style="max-width: 180px">{{ props.row.patientName }}</div>
          <div class="text-caption text-grey-7">{{ props.row.patientAgeGender }}</div>
        </q-td>
        <q-td key="analyzer" :props="props">
          <span>{{ props.row.analyzerName || 'ручне' }}</span>
          <q-badge v-if="props.row.isLockedOut" color="purple-6" class="q-ml-xs"><q-icon name="lock" size="10px" /> lock</q-badge>
        </q-td>
        <q-td key="test" :props="props">
          <span class="text-weight-bold">{{ props.row.testCode }}</span>
          <span class="text-grey-7 q-ml-xs">{{ props.row.testName }}</span>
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
            <span class="text-caption text-grey-7 q-ml-xs">{{ props.row.unit }}</span>
            <q-badge v-if="props.row.isCalculated" outline color="indigo-6" class="q-ml-xs" label="розрах." data-testid="badge-calc"><q-tooltip>Обчислено за формулою: {{ props.row.formula }}</q-tooltip></q-badge>
            <q-badge v-if="props.row.dilutionFactor > 1" outline color="deep-purple-6" class="q-ml-xs" :label="'1:' + props.row.dilutionFactor" data-testid="badge-dilution"><q-tooltip>Зразок розведено 1:{{ props.row.dilutionFactor }}; результат перераховано на вихідний зразок</q-tooltip></q-badge>
            <q-badge v-if="props.row.rerunCount > 0 && !props.row.isCalculated" outline color="purple-6" class="q-ml-xs" label="повтор" data-testid="badge-rerun"><q-tooltip>Повторів: {{ props.row.rerunCount }}. Усі вимірювання збережено в історії</q-tooltip></q-badge>
            <q-badge v-if="props.row.status === 'RERUN' && props.row.plannedDilution > 1" color="deep-purple-6" class="q-ml-xs" :label="'повтор з розведенням 1:' + props.row.plannedDilution" />
            <q-badge v-if="props.row.outOfLinearity" color="orange-8" class="q-ml-xs" label="поза лінійністю"><q-tooltip>Значення вийшло за лінійний діапазон приладу</q-tooltip></q-badge>
          </div>
        </q-td>
        <q-td key="reference" :props="props">{{ referenceDisplay(props.row) || '—' }}</q-td>
        <q-td key="flag" :props="props" class="text-center"><flag-marker :flag="props.row.flag || 'NONE'" /></q-td>
        <q-td key="delta" :props="props" class="text-right">
          <span :class="props.row.deltaAlert ? 'text-orange-9 text-weight-bold' : 'text-grey-8'">{{ props.row.deltaPercent | pct }}</span>
          <q-icon v-if="props.row.deltaAlert" name="trending_up" color="orange-9" size="14px"><q-tooltip>Delta-check: попереднє {{ props.row.previousValue | num }} ({{ props.row.previousAt | datetime }})</q-tooltip></q-icon>
        </q-td>
        <q-td key="status" :props="props"><status-chip :value="props.row.status" type="test" /></q-td>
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
import { flagMeta } from '../../../utils/statuses';
import { referenceDisplay, formatNumber, parseDecimal } from '../../../utils/format';
import { enterBlockReason, verifyBlockReason, rightBlockReason, resultRulesContext, RERUN_OPERATION, REJECT_OPERATION, DELETE_OPERATION } from '../../../utils/resultRules';

const CLOSED = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED'];
const CLOSED_REASON = 'Результат верифіковано або відхилено. Для зміни поверніть його в роботу в картці направлення';

export default {
  name: 'WorklistTable',
  props: {
    rows: { type: Array, default: () => [] },
    loading: { type: Boolean, default: false },
    selected: { type: Array, default: () => [] },
    selectedId: { type: String, default: null },
    height: { type: String, default: '52vh' }
  },
  data () {
    return {
      editingId: null,
      editValue: '',
      saving: false,
      columns: [
        { name: 'barcode', label: 'Штрихкод', field: 'barcode', align: 'left', sortable: true },
        { name: 'orderNumber', label: '№ замовл.', field: 'orderNumber', align: 'left', sortable: true },
        { name: 'journalNumber', label: '№ журналу', field: 'journalNumber', align: 'left', sortable: true },
        { name: 'patient', label: 'Пацієнт', field: 'patientName', align: 'left', sortable: true },
        { name: 'analyzer', label: 'Аналізатор', field: 'analyzerName', align: 'left', sortable: true },
        { name: 'test', label: 'Тест', field: 'testCode', align: 'left', sortable: true },
        { name: 'value', label: 'Результат', field: 'value', align: 'right', sortable: true },
        { name: 'reference', label: 'Норма', align: 'left' },
        { name: 'flag', label: 'Прапорець', field: 'flag', align: 'center', sortable: true },
        { name: 'delta', label: 'Δ%', field: 'deltaPercent', align: 'right', sortable: true },
        { name: 'status', label: 'Статус', field: 'status', align: 'left', sortable: true },
        { name: 'actions', label: 'Дії', align: 'right' }
      ]
    };
  },
  computed: {
    selectedProxy: {
      get () { return this.selected; },
      set (v) { this.$emit('update:selected', v); }
    },
    tests () { return this.$store.getters['dictionaries/items']('tests'); },
    rules () { return resultRulesContext(this.$store); }
  },
  methods: {
    referenceDisplay,
    rowActions (row) {
      const { rights, roles, clinic } = this.rules;
      const enterReason = CLOSED.includes(row.status) ? CLOSED_REASON : enterBlockReason(row, rights);
      const verifyRight = verifyBlockReason(rights, roles, clinic);
      const verifyState = ['RESULTED', 'NEEDS_REVIEW'].includes(row.status) ? '' : 'Верифікувати можна показник зі статусом «Є результат» або «Очікує лікаря»';
      const rerunReason = rightBlockReason(rights, RERUN_OPERATION);
      const rejectReason = rightBlockReason(rights, REJECT_OPERATION);
      const delRight = rightBlockReason(rights, DELETE_OPERATION);
      const delState = (row.resultId || (row.value !== undefined && row.value !== null)) ? '' : 'Результату ще немає';
      return [
        { key: 'edit', icon: 'edit_note', color: 'primary', label: 'Ввести результат (Enter — зберегти, Esc — скасувати)', disabled: !!enterReason, reason: enterReason, handler: () => this.startEdit(row) },
        { key: 'verify', icon: 'how_to_reg', color: 'green-8', label: 'Верифікувати', disabled: !!(verifyRight || verifyState), reason: verifyRight || verifyState, handler: () => this.$emit('verify', row) },
        { key: 'rerun', icon: 'replay', color: 'purple-6', label: 'Повтор', disabled: !!rerunReason, reason: rerunReason, handler: () => this.$emit('rerun', row) },
        { key: 'reject', icon: 'block', color: 'negative', label: 'Відхилити', disabled: !!rejectReason, reason: rejectReason, handler: () => this.$emit('reject', row) },
        { key: 'delete', icon: 'delete', color: 'grey-7', label: 'Видалити результат', disabled: !!(delRight || delState), reason: delRight || delState, handler: () => this.$emit('delete', row) },
        { key: 'sample', icon: 'biotech', color: 'teal-7', label: 'Обробка зразка', disabled: !row.barcode, reason: 'У показника немає штрихкоду проби', to: row.barcode ? { name: 'lab-sample-processing', params: { barcode: row.barcode } } : undefined }
      ];
    },
    rowClass (row) {
      const cls = [];
      if (row.orderTestId === this.selectedId) cls.push('row-selected');
      if (row.flag === 'CRIT_LOW' || row.flag === 'CRIT_HIGH') cls.push('bg-red-1');
      else if (row.status === 'VERIFIED' || row.status === 'AUTO_VERIFIED') cls.push('row-status--closed');
      else if (row.status === 'REJECTED') cls.push('row-status--rejected');
      if (row.isCito) cls.push('row-status--cito');
      return cls.join(' ');
    },
    testDef (row) { return this.tests.find(t => t.code === row.testCode) || null; },
    isDropdown (row) { return row.resultType === 'DROPDOWN' || (this.testDef(row) && this.testDef(row).resultType === 'DROPDOWN'); },
    dropdownOptions (row) { return row.dropdownOptions || (this.testDef(row) && this.testDef(row).dropdownOptions) || ['Позитивний', 'Негативний', 'Сумнівний']; },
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
      this.editingId = row.orderTestId;
      this.editValue = row.value === null || row.value === undefined ? '' : (isNaN(Number(row.value)) ? row.value : String(row.value).replace('.', ','));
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
          const idx = this.rows.findIndex(r => r.orderTestId === row.orderTestId);
          const next = this.rows.slice(idx + 1).find(r => !CLOSED.includes(r.status) && !enterBlockReason(r, this.rules.rights));
          if (next) this.startEdit(next);
        }
      } catch (e) {
        this.$q.notify({ type: 'negative', message: e.userMessage || 'Не вдалося зберегти результат', timeout: 4000 });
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
</style>
