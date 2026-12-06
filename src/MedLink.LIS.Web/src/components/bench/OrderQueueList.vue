<template>
  <div class="bq-list scroll-y" :class="{ 'bq-list--acc': accordion }" tabindex="0" data-testid="benchQueue" @keydown="onKey" @focus="$emit('zone', 'queue')">
    <div v-if="loading && !items.length" class="q-pa-md"><q-skeleton v-for="i in 6" :key="i" type="rect" height="40px" class="q-mb-sm" /></div>
    <div v-else-if="!items.length" class="q-pa-lg text-center text-grey-7" data-testid="benchQueueEmpty">
      <div>{{ emptyText }}</div>
      <q-btn v-if="filtered" flat dense no-caps color="primary" :label="$tr('Скинути фільтри')" class="q-mt-sm" @click="$emit('reset-filters')" />
    </div>
    <!-- Віртуальна прокрутка: у DOM лише видимі рядки з запасом (черга ХОКЛ — сотні направлень).
         scroll-target=null — прокручує сам .bq-list (найближчий .scroll-y), тож фокус і клавіші лишаються на benchQueue. -->
    <q-virtual-scroll
      v-else
      ref="vs"
      class="bq-vs"
      :items="items"
      :scroll-target="null"
      :virtual-scroll-item-size="itemSize"
      :virtual-scroll-slice-size="slice"
    >
      <template v-slot="{ item: it }">
        <div :key="it.orderId" class="bq-row">
          <div
            class="bq-item"
            :class="itemClass(it)"
            :data-testid="'benchQueueItem'"
            :data-order-id="it.orderId"
            @mousedown.prevent
            @click="onItemClick(it)"
          >
            <div class="bq-r1">
              <q-icon v-if="accordion" :name="it.orderId === selectedId ? 'expand_more' : 'chevron_right'" size="18px" color="grey-7" class="q-mr-xs" />
              <span class="bq-name">{{ it.patientName }}</span>
              <span class="bq-age">{{ it.patientAgeGender }}</span>
              <span v-if="it.isCito" class="bq-time bq-time--cito">CITO<template v-if="citoLeft(it)"> · {{ citoLeft(it) }}</template></span>
              <span v-else class="bq-time">{{ it.receivedAt || it.orderDatetime | time }}</span>
            </div>
            <div class="bq-r2">
              <span class="bq-num">{{ numberOf(it) }}</span>
              <span class="bq-svc">{{ it.servicesShort }}</span>
              <span class="bq-pr">
                <span v-if="it.critical" class="bq-cnt bq-cnt--cr">✕{{ it.critical }}</span>
                <span v-if="it.attention" class="bq-cnt bq-cnt--ab">↑↓{{ it.attention }}</span>
                <span v-if="it.corrected" class="bq-cnt bq-cnt--co">✎{{ it.corrected }}</span>
                <span class="bq-frac">{{ it.withResult }}/{{ it.total }}</span>
                <span class="bq-bar" :class="{ 'bq-bar--full': it.withResult === it.total }"><i :style="{ width: pct(it) + '%' }" /></span>
              </span>
            </div>
          </div>
          <div v-if="accordion && it.orderId === selectedId" class="bq-acc-body" data-testid="benchAccordionBody">
            <slot name="expanded" :item="it" />
          </div>
        </div>
      </template>
    </q-virtual-scroll>
  </div>
</template>

<script>
import { formatTime } from '../../utils/format';

/** Висота рядка черги: 2 × 19 px + відступи 8 px + межа 1 px; точні висоти віртуальна прокрутка вимірює сама */
const ITEM_SIZE = 47;
/** Скільки рядків тримати в DOM (видимі + запас до й після) */
const SLICE = 60;

/** Ліва черга направлень (рішення 4.4): два рядки по 20 px, смуга критичного/CITO, лічильники ✕ ↑↓ ✎ і прогрес */
export default {
  name: 'OrderQueueList',
  filters: { time: v => (v ? formatTime(v) : '') },
  props: {
    items: { type: Array, default: () => [] },
    selectedId: { type: String, default: null },
    queueNumber: { type: String, default: 'order' },
    loading: { type: Boolean, default: false },
    accordion: { type: Boolean, default: false },
    filtered: { type: Boolean, default: false },
    emptyText: { type: String, default: '' }
  },
  data () { return { now: Date.now(), timer: null, itemSize: ITEM_SIZE, slice: SLICE }; },
  mounted () { this.timer = setInterval(() => { this.now = Date.now(); }, 30000); },
  beforeDestroy () { clearInterval(this.timer); this.timer = null; },
  watch: {
    selectedId () { this.$nextTick(this.scrollToSelected); },
    // черга з'явилась після завантаження (перехід з картки направлення) — показати вибране
    items (v, old) { if (v.length && !(old && old.length)) this.$nextTick(this.scrollToSelected); }
  },
  methods: {
    pct (it) { return it.total ? Math.round(100 * it.withResult / it.total) : 0; },
    numberOf (it) { return this.queueNumber === 'journal' && it.regNumbers && it.regNumbers.length ? it.regNumbers.join(', ') : it.orderNumber; },
    citoLeft (it) {
      if (!it.citoDueAt) return '';
      const min = Math.round((new Date(it.citoDueAt).getTime() - this.now) / 60000);
      return min >= 0 ? this.$tr('{0} хв', [min]) : this.$tr('прострочено {0} хв', [-min]);
    },
    itemClass (it) {
      return {
        'bq-item--sel': it.orderId === this.selectedId,
        'bq-item--crit': it.critical > 0,
        'bq-item--cito': it.isCito,
        'bq-item--done': it.reviewState === 'VERIFIED'
      };
    },
    /** Прокрутити до вибраного рядка; видимий рядок не зсувається (як scrollIntoView «nearest»). Рядка може не бути в DOM — тому за індексом. */
    scrollToSelected () {
      if (this.accordion || !this.$refs.vs || !this.selectedId) return;
      const i = this.items.findIndex(x => x.orderId === this.selectedId);
      if (i >= 0) this.$refs.vs.scrollTo(i);
    },
    onItemClick (it) {
      // mousedown.prevent не дає фокусу перейти на внутрішній контейнер віртуальної прокрутки; фокус — на саму чергу, як раніше
      this.focus();
      this.$emit('select', it);
    },
    move (delta) {
      if (!this.items.length) return;
      const i = this.items.findIndex(x => x.orderId === this.selectedId);
      const n = delta === 'first' ? 0 : delta === 'last' ? this.items.length - 1 : Math.min(this.items.length - 1, Math.max(0, (i < 0 ? -1 : i) + delta));
      this.$emit('select', this.items[n]);
    },
    onKey (e) {
      // клавіші всередині розгорнутого акордеону обробляє таблиця; контейнер віртуальної прокрутки — частина самої черги
      if (e.target !== this.$el && !(e.target && e.target.classList && e.target.classList.contains('q-virtual-scroll__content'))) return;
      if (e.code === 'ArrowDown' && !e.altKey && !e.ctrlKey) { e.preventDefault(); this.move(1); } else if (e.code === 'ArrowUp' && !e.altKey && !e.ctrlKey) { e.preventDefault(); this.move(-1); } else if (e.code === 'Home') { e.preventDefault(); this.move('first'); } else if (e.code === 'End') { e.preventDefault(); this.move('last'); } else if (e.code === 'Enter' || e.code === 'NumpadEnter' || e.code === 'ArrowRight') { if (e.ctrlKey) return; e.preventDefault(); this.$emit('enter'); }
    },
    focus () { if (this.$el && this.$el.focus) this.$el.focus(); }
  }
};
</script>

<style>
.bq-list { overflow: auto; height: 100%; outline: none; }
.bq-item { position: relative; padding: 4px 10px 4px 13px; border-bottom: 1px solid #eef1f5; cursor: pointer; }
.bq-item::before { content: ""; position: absolute; left: 0; top: 0; bottom: 0; width: 3px; }
.bq-item--crit::before { background: #c62828; }
.bq-item--cito::before { background: #f08a3c; }
.bq-item--crit.bq-item--cito::before { background: linear-gradient(#c62828 50%, #f08a3c 50%); }
.bq-item:hover { background: #fafcff; }
.bq-item--sel, .bq-item--sel:hover { background: #e8f0fa; box-shadow: inset 0 0 0 1px #b8cfec; }
.bq-item--done { opacity: .55; }
.bq-r1, .bq-r2 { display: flex; align-items: center; gap: 6px; white-space: nowrap; height: 19px; line-height: 19px; }
.bq-name { font-weight: 600; overflow: hidden; text-overflow: ellipsis; }
.bq-age { color: #6b7280; font-size: 12px; }
.bq-time { margin-left: auto; font-size: 12px; color: #6b7280; }
.bq-time--cito { color: #e65100; font-weight: 600; }
.bq-r2 { font-size: 12px; color: #6b7280; }
.bq-num { font-family: Consolas, 'Courier New', monospace; color: #1f2937; }
.bq-svc { overflow: hidden; text-overflow: ellipsis; min-width: 0; flex: 1; }
.bq-pr { margin-left: auto; display: flex; align-items: center; gap: 6px; }
.bq-cnt { font-weight: 700; font-size: 11.5px; }
.bq-cnt--cr { color: #c62828; }
.bq-cnt--ab { color: #a86400; }
.bq-cnt--co { color: #a86400; }
.bq-frac { color: #4b5563; }
.bq-bar { width: 38px; height: 4px; border-radius: 2px; background: #e3e8ef; overflow: hidden; display: inline-block; }
.bq-bar i { display: block; height: 100%; background: #7aa5d8; }
.bq-bar--full i { background: #8cbf8f; }
.bq-acc-body { border-bottom: 2px solid #b8cfec; background: #fff; }
</style>
