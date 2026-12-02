<template>
  <div class="bi-funnel">
    <template v-for="(s, i) in steps">
      <div v-if="i > 0" :key="'g' + i" class="bi-funnel__gap">
        <span v-if="s.gapText">{{ s.gapText }}</span>
      </div>
      <div :key="'s' + i" class="bi-funnel__row">
        <div class="bi-funnel__label">{{ s.label }}</div>
        <div class="bi-funnel__track">
          <div class="bi-funnel__bar" :style="{ width: Math.max(4, s.pct) + '%', background: color }">{{ s.value }}</div>
        </div>
        <div class="bi-funnel__pct">{{ s.pctText }}</div>
      </div>
    </template>
  </div>
</template>

<script>
// Воронка: етапи зверху вниз зі звуженням смуги, між етапами — середній час переходу.
export default {
  name: 'BiFunnel',
  props: {
    steps: { type: Array, default: () => [] },
    color: { type: String, default: '#0178BC' }
  }
};
</script>

<style scoped>
.bi-funnel__row { display: flex; align-items: center; gap: 8px; font-size: 12px; }
.bi-funnel__label { flex: 0 0 22%; color: #374151; }
.bi-funnel__track { flex: 1 1 auto; display: flex; justify-content: center; }
.bi-funnel__bar { color: #fff; font-weight: 600; text-align: center; border-radius: 3px; padding: 5px 0; min-width: 40px; transition: width .2s; }
.bi-funnel__pct { flex: 0 0 52px; text-align: right; color: #6b7280; }
.bi-funnel__gap { margin-left: 22%; padding: 1px 0 1px 12px; font-size: 11px; color: #6b7280; border-left: 2px dotted #cbd5e1; min-height: 14px; }
</style>
