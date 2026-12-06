<template>
  <div class="bdp" :class="{ 'bdp--fill': fill }" data-testid="benchDetail">
    <q-linear-progress v-if="loading" indeterminate size="2px" color="primary" class="bdp-progress" />
    <template v-if="detail">
      <order-header :header="detail.header" :done="done" :total="detail.tests.length">
        <template v-slot:actions>
          <q-btn v-if="role !== 'doctor'" unelevated dense no-caps color="primary" icon="keyboard" :label="$tr('Ввести вручну')" :disable="!hasEmpty" data-testid="benchManualEntry" @click="$refs.grid.focusFirst()" />
          <q-btn outline dense no-caps color="primary" icon="assignment" :label="$tr('Картка направлення')" data-testid="benchOpenOrder" @click="$emit('open-order', { orderId: detail.header.orderId })" />
        </template>
      </order-header>
      <div v-if="critical.length" class="bdp-crit" data-testid="benchCriticalBar">
        <q-icon name="close" size="16px" />
        <b>{{ $tr('Критичне') }}:</b>
        <span v-for="c in critical" :key="c.orderTestId" class="q-mr-md">{{ c.testName || c.testCode }} {{ dec(c.value) }} {{ c.unit | unit }}<template v-if="c.referenceDisplay"> ({{ $tr('норма {0}', [c.referenceDisplay]) }})</template></span>
      </div>
      <div class="bdp-tb">
        <q-btn-toggle v-model="chip" dense no-caps unelevated rounded size="sm" toggle-color="blue-1" toggle-text-color="primary" color="white" text-color="grey-9" class="bdp-chips"
          :options="[{ value: 'all', label: $tr('Усі {0}', [detail.tests.length]) }, { value: 'dev', label: $tr('Відхилення {0}', [deviations.length]) }, { value: 'empty', label: $tr('Без результату {0}', [emptyCount]) }]" data-testid="benchChips" />
        <q-space />
        <columns-menu :prefs="prefs" :role="role" @update="$emit('update-prefs', $event)" @scanner="$emit('scanner', $event)" />
      </div>
      <div class="bdp-grid">
        <order-tests-grid
          ref="grid"
          :tests="shown"
          :role="role"
          :columns="columns"
          :source-icon="sourceIcon"
          :order="prefs.order"
          :enter-moves="prefs.enterMoves"
          :reviewed="reviewed"
          :selected="selected"
          v-on="$listeners"
          @update:selected="$emit('update:selected', $event)"
        />
      </div>
      <div v-if="role === 'doctor'" class="bdp-foot" data-testid="benchVerifyBar">
        <span>{{ $tr('Переглянуто відхилень {0} з {1}', [reviewedDeviations, deviationsOpen.length]) }}</span>
        <q-btn v-if="reviewedDeviations < deviationsOpen.length" flat dense no-caps color="primary" :label="$tr('Перейти ({0})', [deviationsOpen.length - reviewedDeviations])" @click="chip = 'dev'" />
        <q-space />
        <q-btn unelevated no-caps color="green-8" icon="how_to_reg" :disable="!toVerify.length || !!verifyBlock" :loading="verifying" data-testid="benchVerifyOrder" @click="$emit('verify-order', toVerify)">
          {{ $tr('Верифікувати направлення ({0})', [toVerify.length]) }}<span class="bench-kbd q-ml-sm" style="background: transparent; color: inherit; border-color: rgba(255,255,255,.5)">Ctrl+Enter</span>
          <q-tooltip v-if="verifyBlock">{{ verifyBlock }}</q-tooltip>
        </q-btn>
      </div>
      <div v-else-if="selected.length" class="bdp-foot">
        <span>{{ $tr('Вибрано {0}', [selected.length]) }}</span>
        <q-btn flat dense no-caps color="grey-8" :label="$tr('Зняти вибір')" @click="$emit('update:selected', [])" />
      </div>
    </template>
    <div v-else-if="!loading" class="q-pa-xl text-center text-grey-6">{{ emptyText }}</div>
  </div>
</template>

<script>
import OrderHeader from './OrderHeader.vue';
import OrderTestsGrid from './OrderTestsGrid.vue';
import ColumnsMenu from './ColumnsMenu.vue';
import { formatNumber } from '../../utils/format';
import { hasRowValue } from '../../utils/worklistView';

const CLOSED = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED'];
const DEV = ['LOW', 'HIGH', 'ABNORMAL', 'CRIT_LOW', 'CRIT_HIGH'];

/** Права панель master-detail (і тіло розгорнутого направлення в акордеоні): шапка, критичне, чипи, таблиця, футер дій */
export default {
  name: 'OrderDetailPane',
  components: { OrderHeader, OrderTestsGrid, ColumnsMenu },
  props: {
    detail: { type: Object, default: null },
    loading: { type: Boolean, default: false },
    role: { type: String, default: 'tech' },
    prefs: { type: Object, required: true },
    columns: { type: Array, required: true },
    sourceIcon: { type: Boolean, default: false },
    reviewed: { type: Object, default: () => ({}) },
    selected: { type: Array, default: () => [] },
    verifying: { type: Boolean, default: false },
    verifyBlock: { type: String, default: '' },
    fill: { type: Boolean, default: true },
    emptyText: { type: String, default: '' }
  },
  data () { return { chip: 'all' }; },
  computed: {
    tests () { return this.detail ? this.detail.tests : []; },
    done () { return this.tests.filter(hasRowValue).length; },
    hasEmpty () { return this.tests.some(t => !hasRowValue(t) && !CLOSED.includes(t.status)); },
    emptyCount () { return this.tests.filter(t => !hasRowValue(t)).length; },
    deviations () { return this.tests.filter(t => hasRowValue(t) && DEV.includes(t.flag)); },
    deviationsOpen () { return this.deviations.filter(t => !CLOSED.includes(t.status)); },
    reviewedDeviations () { return this.deviationsOpen.filter(t => this.reviewed[t.orderTestId]).length; },
    critical () { return this.tests.filter(t => (t.flag === 'CRIT_LOW' || t.flag === 'CRIT_HIGH') && !CLOSED.includes(t.status)); },
    toVerify () { return this.tests.filter(t => hasRowValue(t) && !CLOSED.includes(t.status) && t.status !== 'PENDING' && t.status !== 'IN_ANALYSIS'); },
    shown () {
      if (this.chip === 'dev') return this.deviations;
      if (this.chip === 'empty') return this.tests.filter(t => !hasRowValue(t));
      return this.tests;
    }
  },
  watch: { 'detail.header.orderId' () { this.chip = 'all'; } },
  methods: {
    dec (v) { return v === null || v === undefined ? '' : (isNaN(Number(v)) ? v : formatNumber(v)); },
    focusFirst () { if (this.$refs.grid) this.$refs.grid.focusFirst(); },
    grid () { return this.$refs.grid || null; }
  }
};
</script>

<style>
.bdp { display: flex; flex-direction: column; min-height: 0; position: relative; background: #fff; }
.bdp--fill { height: 100%; }
.bdp-progress { position: absolute; top: 0; left: 0; right: 0; z-index: 3; }
.bdp-crit { display: flex; align-items: center; gap: 8px; padding: 4px 12px; background: #fdecec; color: #c62828; border-bottom: 1px solid #f6caca; font-size: 12.5px; white-space: nowrap; overflow: hidden; }
.bdp-tb { display: flex; align-items: center; gap: 6px; padding: 4px 12px; border-bottom: 1px solid #e3e8ef; }
.bdp-chips .q-btn { border: 1px solid #cfd6df; margin-right: 6px; border-radius: 13px !important; }
.bdp-grid { flex: 1; min-height: 0; }
.bdp:not(.bdp--fill) .bdp-grid { max-height: none; }
.bdp-foot { display: flex; align-items: center; gap: 10px; padding: 6px 12px; border-top: 1px solid #e3e8ef; background: #f8fafc; font-size: 12.5px; }
</style>
