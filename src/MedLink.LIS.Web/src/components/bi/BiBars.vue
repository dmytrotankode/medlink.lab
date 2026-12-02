<template>
  <div class="bi-bars">
    <div v-for="(r, i) in rows" :key="i" class="bi-bars__row" :class="{ 'cursor-pointer': clickable }" @click="clickable && $emit('select', r)">
      <div class="bi-bars__label ellipsis" :title="r.label">{{ r.label }}</div>
      <div class="bi-bars__track">
        <div class="bi-bars__fill" :style="{ width: width(r) + '%', background: r.color || color }" />
      </div>
      <div class="bi-bars__value">{{ r.text != null ? r.text : r.value }}</div>
    </div>
  </div>
</template>

<script>
// Горизонтальні смуги «підпис — значення» для дашбордів.
export default {
  name: 'BiBars',
  props: {
    rows: { type: Array, default: () => [] },
    max: { type: Number, default: null },
    color: { type: String, default: '#0178BC' },
    clickable: { type: Boolean, default: false }
  },
  computed: {
    top () { return this.max || Math.max(1, ...this.rows.map(r => Number(r.value) || 0)); }
  },
  methods: {
    width (r) { return Math.max(0, Math.min(100, (Number(r.value) || 0) / this.top * 100)); }
  }
};
</script>

<style scoped>
.bi-bars__row { display: flex; align-items: center; gap: 8px; margin-bottom: 4px; font-size: 12px; }
.bi-bars__label { flex: 0 0 38%; color: #374151; }
.bi-bars__track { flex: 1 1 auto; height: 10px; background: #eef2f6; border-radius: 3px; overflow: hidden; }
.bi-bars__fill { height: 100%; border-radius: 3px; }
.bi-bars__value { flex: 0 0 64px; text-align: right; font-weight: 600; color: #1f2937; }
</style>
