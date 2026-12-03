<template>
  <svg v-if="labels.length" :viewBox="`0 0 ${w} ${h}`" class="bi-columns" preserveAspectRatio="none">
    <g v-for="t in ticks" :key="'t' + t">
      <line :x1="pad.l" :x2="w - pad.r" :y1="y(t)" :y2="y(t)" stroke="#eef2f6" />
      <text :x="pad.l - 4" :y="y(t) + 3" text-anchor="end" font-size="9" fill="#6b7280">{{ t }}</text>
    </g>
    <g v-for="(l, i) in labels" :key="'c' + i">
      <rect v-for="(b, k) in bars(i)" :key="k" :x="b.x" :y="b.y" :width="b.w" :height="b.h" :fill="b.color" rx="1"><title>{{ l }}: {{ b.value }}</title></rect>
    </g>
    <polyline v-if="line" :points="linePoints" fill="none" :stroke="line.color || '#C10015'" stroke-width="2" />
    <g v-if="line && line.percent">
      <line :x1="pad.l" :x2="w - pad.r" :y1="yp(80)" :y2="yp(80)" stroke="#9ca3af" stroke-dasharray="3 3" />
      <text :x="w - pad.r + 3" :y="yp(80) + 3" font-size="9" fill="#6b7280">80%</text>
      <circle v-for="(v, i) in line.values" :key="'lp' + i" :cx="cx(i)" :cy="yp(v)" r="2.5" :fill="line.color || '#C10015'"><title>{{ labels[i] }}: {{ v }}%</title></circle>
    </g>
    <g v-else-if="line">
      <circle v-for="(v, i) in line.values" v-show="v != null" :key="'lq' + i" :cx="cx(i)" :cy="y(v || 0)" r="2" :fill="line.color || '#C10015'"><title>{{ labels[i] }}: {{ v }}</title></circle>
    </g>
    <g v-for="(m, i) in markers" :key="'m' + i">
      <line :x1="mx(m.pos)" :x2="mx(m.pos)" :y1="pad.t" :y2="h - pad.b" :stroke="m.color" stroke-width="1.5" stroke-dasharray="4 3" />
      <text :x="mx(m.pos) + 3" :y="pad.t + 9 + i * 11" font-size="9" :fill="m.color">{{ m.label }}</text>
    </g>
    <g v-if="legend && named.length">
      <g v-for="(s, i) in named" :key="'lg' + i" :transform="`translate(${pad.l + 6 + i * 110}, ${h - 4})`">
        <rect :width="8" :height="8" :y="-8" :fill="s.color" rx="1" />
        <text :x="12" :y="0" font-size="9" fill="#374151">{{ s.name }}</text>
      </g>
      <g v-if="line && line.name" :transform="`translate(${pad.l + 6 + named.length * 110}, ${h - 4})`">
        <rect :width="10" :height="2" :y="-5" :fill="line.color || '#C10015'" />
        <text :x="14" :y="0" font-size="9" fill="#374151">{{ line.name }}</text>
      </g>
    </g>
    <text v-for="(l, i) in labels" v-show="showLabel(i)" :key="'x' + i" :x="cx(i)" :y="h - pad.b + 11" text-anchor="middle" font-size="8" fill="#6b7280">{{ l }}</text>
  </svg>
</template>

<script>
// Вертикальні стовпчики (згруповані чи складені) з необов'язковою лінією поверх (ковзне середнє, накопичена частка Парето) і вертикальними маркерами.
export default {
  name: 'BiColumns',
  props: {
    labels: { type: Array, default: () => [] },
    series: { type: Array, default: () => [] },
    stacked: { type: Boolean, default: false },
    line: { type: Object, default: null },
    markers: { type: Array, default: () => [] },
    legend: { type: Boolean, default: false },
    height: { type: Number, default: 200 },
    labelEvery: { type: Number, default: 1 }
  },
  data () { return { w: 600 }; },
  computed: {
    h () { return this.height; },
    pad () { return { l: 34, r: this.line && this.line.percent ? 26 : 8, t: 8, b: this.legend ? 30 : 20 }; },
    named () { return this.series.filter(s => s.name); },
    top () {
      const n = this.labels.length;
      let m = 1;
      for (let i = 0; i < n; i++) {
        const vals = this.series.map(s => Number(s.values[i]) || 0);
        m = Math.max(m, this.stacked ? vals.reduce((a, b) => a + b, 0) : Math.max(...vals));
      }
      if (this.line && !this.line.percent) m = Math.max(m, ...this.line.values.map(v => Number(v) || 0));
      return this.nice(m);
    },
    ticks () { return [0, 1, 2, 3, 4].map(i => Math.round(this.top * i / 4)); },
    linePoints () { return this.line.values.map((v, i) => (v == null ? null : `${this.cx(i)},${this.line.percent ? this.yp(v) : this.y(v)}`)).filter(Boolean).join(' '); }
  },
  methods: {
    nice (m) { const p = Math.pow(10, Math.floor(Math.log10(m))); const f = m / p; return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p; },
    slot () { return (this.w - this.pad.l - this.pad.r) / Math.max(1, this.labels.length); },
    cx (i) { return this.pad.l + this.slot() * (i + 0.5); },
    mx (pos) { return this.pad.l + this.slot() * pos; },
    y (v) { return this.pad.t + (1 - Math.min(v, this.top) / this.top) * (this.h - this.pad.t - this.pad.b); },
    yp (v) { return this.pad.t + (1 - Math.min(Math.max(v, 0), 100) / 100) * (this.h - this.pad.t - this.pad.b); },
    showLabel (i) { return i % this.labelEvery === 0; },
    bars (i) {
      const slot = this.slot();
      const inner = slot * 0.8;
      const out = [];
      let acc = 0;
      const n = this.series.length;
      this.series.forEach((s, k) => {
        const v = Number(s.values[i]) || 0;
        if (this.stacked) {
          const y1 = this.y(acc + v); const y0 = this.y(acc);
          out.push({ x: this.cx(i) - inner / 2, y: y1, w: inner, h: Math.max(0, y0 - y1), color: s.color, value: v });
          acc += v;
        } else {
          const bw = inner / n;
          out.push({ x: this.cx(i) - inner / 2 + k * bw, y: this.y(v), w: Math.max(1, bw - 1), h: Math.max(0, this.y(0) - this.y(v)), color: s.color, value: v });
        }
      });
      return out;
    }
  }
};
</script>

<style scoped>
.bi-columns { width: 100%; }
</style>
