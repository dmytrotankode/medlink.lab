<template>
  <div class="bi-heat">
    <table>
      <thead>
        <tr>
          <th />
          <th v-for="(c, j) in cols" :key="j" class="bi-heat__col" :title="c">{{ c }}</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="(r, i) in rowLabels" :key="i">
          <th class="bi-heat__row ellipsis" :title="r">{{ r }}</th>
          <td v-for="(c, j) in cols" :key="j" :style="cellStyle(i, j)" :class="{ 'cursor-pointer': clickable && value(i, j) != null }" @click="clickable && value(i, j) != null && $emit('select', { row: i, col: j })">
            <span v-if="showValues && value(i, j) != null">{{ text ? text(i, j) : value(i, j) }}</span>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<script>
// Теплова карта: values[i][j] (null — порожня клітинка). Шкала: від білого до основного кольору, або «червоний → зелений» для % чутливих.
export default {
  name: 'BiHeat',
  props: {
    rowLabels: { type: Array, default: () => [] },
    cols: { type: Array, default: () => [] },
    values: { type: Array, default: () => [] },
    scale: { type: String, default: 'mono' },
    showValues: { type: Boolean, default: false },
    clickable: { type: Boolean, default: false },
    text: { type: Function, default: null },
    muted: { type: Function, default: null }
  },
  computed: {
    max () { return Math.max(1, ...this.values.flat().filter(v => v != null).map(Number)); }
  },
  methods: {
    value (i, j) { const r = this.values[i]; return r ? r[j] : null; },
    cellStyle (i, j) {
      const v = this.value(i, j);
      if (v == null) return { background: '#f8fafc' };
      const style = {};
      if (this.scale === 'susceptibility') {
        style.background = v >= 90 ? '#c8e6c9' : v >= 80 ? '#e6f4c7' : v >= 60 ? '#fff3c4' : '#ffcdd2';
      } else {
        const a = 0.08 + 0.85 * (Number(v) / this.max);
        style.background = `rgba(1, 120, 188, ${a.toFixed(2)})`;
        if (a > 0.55) style.color = '#fff';
      }
      if (this.muted && this.muted(i, j)) { style.opacity = 0.55; style.fontStyle = 'italic'; }
      return style;
    }
  }
};
</script>

<style scoped>
.bi-heat { overflow-x: auto; }
.bi-heat table { border-collapse: separate; border-spacing: 2px; font-size: 11px; }
.bi-heat td { min-width: 30px; height: 22px; text-align: center; border-radius: 3px; }
.bi-heat__col { font-weight: 500; color: #6b7280; padding: 0 2px; white-space: nowrap; }
.bi-heat__row { font-weight: 500; color: #374151; text-align: left; max-width: 220px; padding-right: 6px; }
</style>
