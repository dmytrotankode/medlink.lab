<template>
  <div class="bh" data-testid="benchOrderHeader">
    <div class="bh-l1">
      <span class="bh-pn">{{ header.patientName }}</span>
      <span class="bh-pa">{{ header.patientAgeGender }}<template v-if="header.department"> · {{ header.department }}</template><template v-if="header.bed"> · {{ $tr('ліжко {0}', [header.bed]) }}</template></span>
      <q-badge v-if="header.isCito" color="deep-orange-6" label="CITO" />
      <q-space />
      <slot name="actions" />
    </div>
    <div class="bh-l2">
      <span>{{ $tr('Направлення') }} <b class="bh-mono">{{ header.orderNumber }}</b></span>
      <span v-if="header.regNumbers && header.regNumbers.length">{{ $tr('Журнал') }} <b class="bh-mono">{{ header.regNumbers.join(', ') }}</b></span>
      <span v-if="header.doctorName" class="bh-doc">{{ $tr('Лікар') }} <b>{{ header.doctorName }}</b></span>
      <span v-for="t in header.tubes" :key="t.barcode" class="bh-tube" :class="{ 'text-negative': t.coldChainViolated || (t.warnings && t.warnings.length) }">
        <q-icon name="science" size="14px" />{{ t.barcode }}
        <q-tooltip v-if="t.warnings && t.warnings.length">{{ t.warnings.join('; ') }}</q-tooltip>
      </span>
      <q-space />
      <span class="bh-prog">{{ $tr('Результатів {0} з {1}', [done, total]) }}
        <span class="bq-bar" :class="{ 'bq-bar--full': done === total }" style="width: 70px"><i :style="{ width: (total ? Math.round(100 * done / total) : 0) + '%' }" /></span>
      </span>
    </div>
  </div>
</template>

<script>
/** Шапка направлення (рішення 4.3): пацієнт один раз і нерухомо; номери, лікар, пробірки, прогрес */
export default {
  name: 'OrderHeader',
  props: {
    header: { type: Object, required: true },
    done: { type: Number, default: 0 },
    total: { type: Number, default: 0 }
  }
};
</script>

<style>
.bh { padding: 8px 12px 6px; border-bottom: 1px solid #e3e8ef; }
.bh-l1 { display: flex; align-items: center; gap: 10px; min-height: 30px; }
.bh-pn { font-size: 16px; font-weight: 700; white-space: nowrap; }
.bh-pa { color: #6b7280; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.bh-l2 { display: flex; align-items: center; gap: 14px; margin-top: 2px; font-size: 12px; color: #6b7280; white-space: nowrap; overflow: hidden; }
.bh-l2 b { color: #1f2937; font-weight: 600; }
.bh-mono { font-family: Consolas, 'Courier New', monospace; }
.bh-tube { display: inline-flex; align-items: center; gap: 3px; font-family: Consolas, 'Courier New', monospace; }
.bh-prog { display: inline-flex; align-items: center; gap: 6px; }
@media (max-width: 1450px) { .bh-doc { display: none; } }
</style>
