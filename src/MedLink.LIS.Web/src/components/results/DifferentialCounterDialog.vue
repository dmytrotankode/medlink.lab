<!--
  FR-TL-008…011: клавіатурний лічильник лейкоцитарної формули / мієлограми.
  Клавіші шаблону рахують клітини, Backspace — відміна, сигнал кожні 50 і при досягненні цілі (100/200/400), далі блокування;
  після завершення % і абсолютні значення записуються в показники замовлення (сервер повторює натискання тим самим алгоритмом).
-->
<template>
  <q-dialog :value="value" persistent @input="$emit('input', $event)" @show="onShow" @hide="detach">
    <q-card style="min-width: 640px; max-width: 98vw" data-testid="counterDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Підрахунок формули — {0}', [orderNumber]) }}</div>
        <q-space />
        <q-btn flat round dense icon="close" :aria-label="$tr('Закрити')" @click="$emit('input', false)" />
      </q-card-section>
      <q-card-section class="q-gutter-sm">
        <div class="row q-col-gutter-sm items-center">
          <div class="col-12 col-sm-6">
            <q-select v-model="templateCode" :options="templates" option-value="code" option-label="name" emit-value map-options dense outlined :label="$tr('Шаблон')" data-guide-id="counter-template" data-testid="counterTemplate" @input="selectTemplate" />
          </div>
          <div class="col-6 col-sm-3">
            <q-select v-model="target" :options="targets" dense outlined :label="$tr('Ціль, клітин')" data-guide-id="counter-target" data-testid="counterTarget" @input="reset" />
          </div>
          <div class="col-6 col-sm-3 text-right">
            <q-btn flat dense :icon="sound ? 'volume_up' : 'volume_off'" :label="sound ? $tr('Звук') : $tr('Без звуку')" data-testid="counterSound" @click="sound = !sound" />
          </div>
        </div>
        <q-linear-progress :value="progress" size="14px" :color="counter && counter.locked() ? 'positive' : 'primary'" data-testid="counterProgress" />
        <div class="text-caption">{{ $tr('Пораховано:') }} <b data-testid="counterTotal">{{ total }}</b> {{ $tr('з {0}', [target]) }}<span v-if="counter && counter.locked()" class="text-positive"> {{ $tr('— ціль досягнуто, введення заблоковано (Backspace — відмінити)') }}</span></div>
        <div class="row q-col-gutter-xs" data-guide-id="counter-cells">
          <div v-for="c in cells" :key="c.code" class="col-6 col-sm-4 col-md-3">
            <q-card flat bordered :class="{ 'bg-blue-1': lastChanged === c.code.toUpperCase() }" class="q-pa-xs cursor-pointer" :data-testid="`counterCell-${c.code}`" @click="press(keyOf(c))">
              <div class="text-caption text-grey-8"><q-badge outline color="primary" :label="keyOf(c)" /> {{ c.name }}</div>
              <div class="text-h6">{{ counts[c.code.toUpperCase()] || 0 }} <span class="text-caption text-grey-7">{{ pct(c) }}%</span></div>
            </q-card>
          </div>
        </div>
        <div v-if="morphology.length" data-guide-id="counter-morph">
          <div class="text-caption text-grey-7">{{ $tr('Морфологія') }}</div>
          <q-option-group v-model="morph" :options="morphOptions" type="checkbox" inline dense data-testid="counterMorph" />
        </div>
        <q-input v-model="comment" dense outlined :label="$tr('Коментар (необов\'язково)')" maxlength="400" />
        <div v-if="error" class="text-negative" data-testid="counterError">{{ error }}</div>
        <div v-for="w in warnings" :key="w" class="text-orange-9 text-caption">{{ w }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скинути')" icon="restart_alt" @click="reset" />
        <q-btn color="primary" icon="save" :label="$tr('Зберегти в результати')" :disable="!counter || !counter.locked()" :loading="saving" data-guide-id="counter-save" data-testid="counterSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { createCounter, playSignal } from '../../utils/differentialCounter';

export default {
  name: 'DifferentialCounterDialog',
  props: { value: Boolean, orderId: { type: String, required: true }, orderNumber: { type: String, default: '' }, testCode: { type: String, default: null }, orderTestId: { type: String, default: null } },
  data () { return { templates: [], templateCode: null, target: 100, counter: null, tick: 0, sound: true, morph: [], comment: '', saving: false, error: '', warnings: [], layout: {} }; },
  computed: {
    template () { return this.templates.find(t => t.code === this.templateCode) || null; },
    cells () { return this.template ? this.template.cells : []; },
    targets () { return this.template ? this.template.allowedTargets : [100]; },
    morphology () { return this.template ? this.template.morphology : []; },
    morphOptions () { return this.morphology.map(m => ({ label: m, value: m })); },
    counts () { return this.tick >= 0 && this.counter ? this.counter.state.counts : {}; },
    total () { return this.tick >= 0 && this.counter ? this.counter.total() : 0; },
    lastChanged () { return this.tick >= 0 && this.counter ? this.counter.state.lastChanged : null; },
    progress () { return this.target ? Math.min(1, this.total / this.target) : 0; }
  },
  methods: {
    keyOf (c) { const k = Object.keys(this.layout).find(x => String(this.layout[x]).toUpperCase() === c.code.toUpperCase()); return k || c.key; },
    pct (c) { return this.counter ? Math.round(this.counter.percent(c.code) * 10) / 10 : 0; },
    async onShow () {
      this.error = ''; this.warnings = [];
      try {
        this.templates = await this.$api.countingTemplates(this.testCode);
        const pref = await this.$api.myPreference('counter.last').catch(() => null);
        const last = pref && pref.value;
        const pick = (last && this.templates.find(t => t.code === last.template)) || this.templates[0];
        if (pick) { this.templateCode = pick.code; this.selectTemplate(); }
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося завантажити шаблони'); }
      window.addEventListener('keydown', this.onKey, true);
    },
    detach () { window.removeEventListener('keydown', this.onKey, true); },
    async selectTemplate () {
      const t = this.template;
      this.target = t ? t.defaultTarget : 100;
      const pref = t ? await this.$api.myPreference('counter.layout.' + t.code.toLowerCase()).catch(() => null) : null;
      this.layout = (pref && pref.value) || {};
      this.reset();
    },
    reset () { this.counter = createCounter(this.cells, this.target, this.layout); this.morph = []; this.tick++; this.warnings = []; this.error = ''; },
    onKey (e) {
      const tag = (e.target && e.target.tagName) || '';
      if (/INPUT|TEXTAREA|SELECT/.test(tag) || e.ctrlKey || e.metaKey || e.altKey) return;
      if (e.key.length === 1 || e.key === 'Backspace') { e.preventDefault(); this.press(e.key); }
    },
    press (key) {
      if (!this.counter) return;
      const ev = this.counter.press(key);
      this.tick++;
      if (this.sound) playSignal(ev);
    },
    async save () {
      this.saving = true; this.error = '';
      try {
        const res = await this.$api.differentialSave({
          orderId: this.orderId, orderTestId: this.orderTestId, templateCode: this.templateCode, target: this.target,
          counts: this.counter.state.counts, morphology: this.morph, comment: this.comment || null
        });
        this.warnings = res.warnings || [];
        await this.$api.setMyPreference('counter.last', { template: this.templateCode }).catch(() => {});
        this.$q.notify({ type: res.failed && res.failed.length ? 'warning' : 'positive', message: _tr('Записано показників: {0}{1}', [res.written.length, res.failed.length ? (_tr(', помилок:') + ' ') + res.failed.length : '']) });
        this.$emit('saved', res);
        if (!this.warnings.length && !res.failed.length) this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти підрахунок'); } finally { this.saving = false; }
    }
  },
  beforeDestroy () { this.detach(); }
};
</script>
