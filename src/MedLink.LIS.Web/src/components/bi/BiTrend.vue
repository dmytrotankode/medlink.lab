<template>
  <svg v-if="labels.length" :viewBox="`0 0 ${w} ${h}`" class="bi-trend" preserveAspectRatio="none">
    <line v-if="target != null" :x1="pad" :x2="w - 4" :y1="y(target)" :y2="y(target)" stroke="#C10015" stroke-dasharray="4 3" stroke-width="1" />
    <g v-for="(s, si) in series" :key="si">
      <polyline :points="points(s.values)" fill="none" :stroke="s.color" :stroke-width="s.width || 2" :stroke-dasharray="s.dash || null" />
      <circle v-for="(v, i) in s.values" v-show="v != null" :key="i" :cx="x(i)" :cy="y(v || 0)" r="2.5" :fill="s.color"><title>{{ labels[i] }}: {{ v }}{{ unit }}</title></circle>
    </g>
    <g v-if="legend">
      <g v-for="(s, i) in series" :key="'lg' + i" :transform="`translate(${pad + 8 + i * 118}, 10)`">
        <line x1="0" x2="14" y1="0" y2="0" :stroke="s.color" :stroke-width="s.width || 2" :stroke-dasharray="s.dash || null" />
        <text x="18" y="3" font-size="9" fill="#374151">{{ s.name }}</text>
      </g>
    </g>
    <text :x="2" :y="10" font-size="9" fill="#6b7280">{{ top }}{{ unit }}</text>
    <text :x="2" :y="h - 18" font-size="9" fill="#6b7280">{{ bottom }}{{ unit }}</text>
    <text v-for="(l, i) in labels" v-show="labels.length <= 14 || i % Math.ceil(labels.length / 14) === 0" :key="'l' + i" :x="x(i)" :y="h - 4" text-anchor="middle" font-size="8" fill="#6b7280">{{ short(l) }}</text>
  </svg>
</template>

<script>
// Тижневий тренд однієї чи кількох серій (лінії), з необов'язковою цільовою лінією.
const MONTHS = ['Січ', 'Лют', 'Бер', 'Кві', 'Тра', 'Чер', 'Лип', 'Сер', 'Вер', 'Жов', 'Лис', 'Гру'];

export default {
  name: 'BiTrend',
  props: {
    labels: { type: Array, default: () => [] },
    series: { type: Array, default: () => [] },
    target: { type: Number, default: null },
    min: { type: Number, default: null },
    maxValue: { type: Number, default: null },
    unit: { type: String, default: '' },
    legend: { type: Boolean, default: false }
  },
  data () { return { w: 600, h: 180, pad: 30 }; },
  computed: {
    all () { return this.series.flatMap(s => s.values).filter(v => v != null).map(Number).concat(this.target != null ? [this.target] : []); },
    top () { return this.maxValue != null ? this.maxValue : Math.ceil(Math.max(1, ...this.all)); },
    bottom () { return this.min != null ? this.min : Math.floor(Math.min(0, ...this.all)); }
  },
  methods: {
    x (i) { return this.pad + i * ((this.w - this.pad - 8) / Math.max(1, this.labels.length - 1)); },
    y (v) { const span = (this.top - this.bottom) || 1; return 8 + (1 - (Number(v) - this.bottom) / span) * (this.h - 34); },
    points (values) { return values.map((v, i) => v == null ? null : `${this.x(i)},${this.y(v)}`).filter(Boolean).join(' '); },
    short (l) { const s = String(l); if (/^\d{4}-\d{2}$/.test(s)) return MONTHS[Number(s.slice(5, 7)) - 1]; return /^\d{4}-\d{2}-\d{2}$/.test(s) ? s.slice(8, 10) + '.' + s.slice(5, 7) : s; }
  }
};
</script>

<style scoped>
.bi-trend { width: 100%; height: 180px; }
</style>
