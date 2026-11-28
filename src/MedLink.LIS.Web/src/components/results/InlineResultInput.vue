<template>
  <div class="row no-wrap items-center justify-end" data-testid="inlineResult">
    <q-select
      v-if="dropdown"
      ref="field"
      v-model="val"
      dense outlined options-dense
      :options="options"
      :error="error"
      hide-bottom-space
      style="min-width: 150px"
      data-testid="inlineResultDropdown"
      @keydown.enter.prevent="commit(false)"
      @keydown.tab.prevent="commit(true)"
      @keydown.esc="$emit('cancel')"
    />
    <q-input
      v-else
      ref="field"
      v-model="val"
      dense outlined
      input-class="text-right"
      :error="error"
      hide-bottom-space
      style="width: 110px"
      data-testid="inlineResultInput"
      :hint="dictHint"
      @input="error = false"
      @keydown.enter.prevent="commit(false)"
      @keydown.tab.prevent="commit(true)"
      @keydown.esc="$emit('cancel')"
    />
    <span v-if="unit" class="text-caption text-grey-7 q-ml-xs">{{ unit }}</span>
    <q-btn flat dense round size="sm" icon="check" color="positive" :aria-label="$tr('Зберегти результат')" :loading="saving" @click="commit(false)"><q-tooltip>{{ $tr('Зберегти (Enter). Tab — зберегти й перейти до наступного показника') }}</q-tooltip></q-btn>
    <q-btn flat dense round size="sm" icon="close" color="grey-7" :aria-label="$tr('Скасувати введення')" @click="$emit('cancel')"><q-tooltip>{{ $tr('Скасувати (Esc)') }}</q-tooltip></q-btn>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
// Введення результату просто в рядку таблиці (картка направлення): Enter — зберегти, Tab — зберегти й перейти далі, Esc — скасувати.
// Зберігає через той самий PUT /results/{orderTestId}, що й робочий стіл: норми, delta-check, рефлекси й прапорці рахує сервер.
import { parseDecimal } from '../../utils/format';

export default {
  name: 'InlineResultInput',
  props: {
    orderTestId: { type: String, required: true },
    initial: { type: [String, Number], default: '' },
    dropdown: { type: Boolean, default: false },
    text: { type: Boolean, default: false },
    options: { type: Array, default: () => [] },
    unit: { type: String, default: '' },
    testCode: { type: String, default: '' }
  },
  data () {
    const v = this.initial;
    return {
      val: v === null || v === undefined ? '' : (typeof v === 'number' ? String(v).replace('.', ',') : v),
      error: false,
      saving: false,
      dict: [],
      allowFreeText: false
    };
  },
  mounted () { this.focus(0); this.loadDictionary(); },
  computed: {
    /** Підказка зі словника результатів (FR-TL-012): коди й значення */
    dictHint () { return this.dict.length ? this.dict.slice(0, 6).map(d => `${d.shortCode} = ${d.value}`).join('; ') : ''; }
  },
  methods: {
    async loadDictionary () {
      if (!this.text || !this.testCode) return;
      try {
        const r = await this.$api.resultDictionary(this.testCode, false);
        this.dict = r.items || [];
        this.allowFreeText = !!(r.allowFreeText && r.allowFreeText[this.testCode]);
      } catch (e) { this.dict = []; }
    },
    focus (attempt) {
      this.$nextTick(() => {
        const f = this.$refs.field;
        if (f && f.focus) f.focus();
        const input = this.$el && this.$el.querySelector('input');
        if (input && document.activeElement === input) { if (input.select) input.select(); return; }
        if (attempt < 5) setTimeout(() => this.focus(attempt + 1), 50);
      });
    },
    askComment (body, moveNext, message) {
      this.$q.dialog({ title: _tr('Підтвердіть значення'), message: (message || _tr('Значення поза фізіологічними межами')) + _tr('. Вкажіть коментар (наприклад, «перевірено повторно»).'), prompt: { model: '', type: 'text', isValid: v => v.trim().length >= 3 }, cancel: true, persistent: true })
        .onOk(async comment => {
          this.saving = true;
          try {
            const res = await this.$api.saveResult(this.orderTestId, { ...body, comment });
            this.$emit('saved', { result: res, next: moveNext });
          } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти результат'), timeout: 5000 }); } finally { this.saving = false; }
        });
    },
    async commit (moveNext) {
      if (this.saving) return;
      const empty = this.val === null || this.val === undefined || String(this.val).trim() === '';
      if (empty) {
        this.error = true;
        this.$q.notify({ type: 'warning', message: _tr('Введіть значення результату'), timeout: 2500 });
        return;
      }
      const body = {};
      if (this.dropdown || this.text) body.stringValue = String(this.val);
      else {
        const n = parseDecimal(this.val);
        if (n === null) body.stringValue = String(this.val);
        else body.numericValue = n;
      }
      this.saving = true;
      try {
        const res = await this.$api.saveResult(this.orderTestId, body);
        (res && res.warnings ? res.warnings : []).forEach(m => this.$q.notify({ type: 'warning', message: m, timeout: 8000 }));
        this.$emit('saved', { result: res, next: moveNext });
      } catch (e) {
        this.error = true;
        // FR-WS-012: значення поза фізіологічними межами — обов'язковий коментар оператора
        if (e.response && e.response.status === 400 && e.response.data && e.response.data.errors && e.response.data.errors.comment) {
          this.askComment(body, moveNext, e.userMessage);
        } else {
          this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти результат'), timeout: 5000 });
        }
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>
