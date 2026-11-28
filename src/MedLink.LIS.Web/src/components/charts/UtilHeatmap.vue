<template>
  <div class="util-heat" data-testid="utilHeatmap">
    <div v-if="rows.length" class="util-heat__scroll">
      <div class="util-heat__grid" :style="{ gridTemplateColumns: '190px repeat(24, minmax(26px, 1fr)) 56px' }">
        <div class="util-heat__corner">{{ $tr('Ресурс') }}</div>
        <div v-for="h in hours" :key="'h' + h" class="util-heat__hour" :class="{ 'util-heat__hour--off': !isWork(h), 'util-heat__hour--peak': isPeak(h) }" :title="hourTitle(h)">{{ pad(h) }}</div>
        <div class="util-heat__hour util-heat__total">{{ $tr('Разом') }}</div>

        <template v-for="r in rows">
          <div :key="r.key + '-l'" class="util-heat__label" :title="r.label">{{ r.label }}</div>
          <div v-for="h in hours" :key="r.key + '-' + h" class="util-heat__cell" :class="{ 'util-heat__cell--off': !isWork(h) }" :style="cellStyle(r.cells[h])" :title="cellTitle(r, h)" :data-testid="`utilCell-${r.key}-${h}`">{{ r.cells[h] ? r.cells[h] : '' }}</div>
          <div :key="r.key + '-t'" class="util-heat__rowtotal">{{ r.total }}</div>
        </template>

        <div class="util-heat__label util-heat__label--foot">{{ $tr('Усього за годину') }}</div>
        <div v-for="h in hours" :key="'f' + h" class="util-heat__foot" :class="{ 'util-heat__foot--peak': isPeak(h) }">{{ grid.columnTotals[h] || '' }}</div>
        <div class="util-heat__rowtotal util-heat__rowtotal--foot">{{ grandTotal }}</div>
      </div>
    </div>
    <empty-state v-else :title="$tr('Даних для теплової карти немає')" icon="grid_off" :hint="$tr('За вибраний період немає подій для цього виду ресурсу')" />

    <div v-if="rows.length" class="row items-center q-mt-sm q-gutter-sm text-caption text-grey-7">
      <span>{{ $tr('Менше') }}</span>
      <div class="util-heat__legend"><span v-for="a in [0.08, 0.25, 0.45, 0.65, 0.85, 1]" :key="a" :style="{ background: color(a) }" /></div>
      <span>{{ $tr('Більше') }}</span>
      <span class="q-ml-md"><span class="util-heat__swatch util-heat__swatch--peak" /> {{ $tr('пікова година') }}</span>
      <span><span class="util-heat__swatch util-heat__swatch--off" /> {{ $tr('поза робочими годинами') }}</span>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { tr } from '../../utils/text';
import EmptyState from '../common/EmptyState.vue';

export default {
  name: 'UtilHeatmap',
  components: { EmptyState },
  props: { grid: { type: Object, required: true } },
  computed: {
    hours () { return Array.from({ length: 24 }, (_, i) => i); },
    rows () { return (this.grid && this.grid.rows) || []; },
    max () { return Number(this.grid.max) || 0; },
    days () { return Number(this.grid.days) || 1; },
    grandTotal () { return this.rows.reduce((s, r) => s + r.total, 0); },
    unitLabel () { return { tests: _tr('показників'), actions: _tr('дій'), samples: _tr('проб'), tickets: _tr('талонів') }[this.grid.unit] || ''; }
  },
  methods: {
    pad (h) { return String(h).padStart(2, '0'); },
    isWork (h) { return (this.grid.workHours || []).includes(h); },
    isPeak (h) { return (this.grid.peakHours || []).includes(h); },
    color (alpha) { return `rgba(1, 120, 188, ${alpha})`; },
    cellStyle (v) {
      if (!v || !this.max) return {};
      const a = Math.max(0.08, v / this.max);
      return { background: this.color(a), color: a > 0.5 ? '#fff' : '#0f3b5c' };
    },
    hourTitle (h) { return this.isPeak(h) ? tr('{0}:00 — пікова година', [this.pad(h)]) : `${this.pad(h)}:00`; },
    cellTitle (r, h) { return tr('{0}, {1}:00 — {2} {3} (у середньому {4} на добу)', [r.label, this.pad(h), r.cells[h], this.unitLabel, (r.cells[h] / this.days).toFixed(1)]); }
  }
};
</script>

<style scoped>
.util-heat__scroll { overflow-x: auto; }
.util-heat__grid { display: grid; gap: 2px; min-width: 900px; align-items: stretch; }
.util-heat__corner, .util-heat__label { font-size: 12px; padding: 4px 6px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.util-heat__corner { color: #6b7280; font-weight: 600; }
.util-heat__label--foot { font-weight: 600; color: #374151; }
.util-heat__hour { font-size: 11px; text-align: center; color: #374151; padding: 4px 0; border-bottom: 3px solid transparent; }
.util-heat__hour--off { color: #b6bcc6; }
.util-heat__hour--peak { border-bottom-color: #f2994a; font-weight: 700; }
.util-heat__total { color: #6b7280; }
.util-heat__cell { font-size: 11px; text-align: center; min-height: 26px; line-height: 26px; border-radius: 3px; background: #f3f5f8; }
.util-heat__cell--off { background: #eceff3; }
.util-heat__rowtotal { font-size: 12px; text-align: right; font-weight: 600; padding: 4px 6px; color: #374151; }
.util-heat__rowtotal--foot { color: #0178bc; }
.util-heat__foot { font-size: 11px; text-align: center; color: #374151; padding: 4px 0; border-top: 1px solid #d9dee5; }
.util-heat__foot--peak { color: #c2620b; font-weight: 700; }
.util-heat__legend { display: inline-flex; gap: 2px; }
.util-heat__legend span { width: 22px; height: 12px; border-radius: 2px; }
.util-heat__swatch { display: inline-block; width: 12px; height: 12px; vertical-align: middle; margin-right: 3px; border-radius: 2px; }
.util-heat__swatch--peak { border-bottom: 3px solid #f2994a; background: #f3f5f8; }
.util-heat__swatch--off { background: #eceff3; }
</style>
