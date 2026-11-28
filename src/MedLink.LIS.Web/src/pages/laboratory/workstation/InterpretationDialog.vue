<!--
  FR-GAP-013 / 013.1 / 013.2: інтерпретація лікаря до показника (або до замовлення), підказки умовних шаблонів, версії.
  Після видачі зміна створює виправлений бланк (сервер додає запис в архів).
-->
<template>
  <q-dialog :value="value" @input="$emit('input', $event)" @show="onShow">
    <q-card style="min-width: 560px; max-width: 96vw" data-testid="interpretationDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Інтерпретація{0}', [row ? ' — ' + row.testCode : '']) }}</div>
        <q-space /><q-btn flat round dense icon="close" :aria-label="$tr('Закрити')" v-close-popup />
      </q-card-section>
      <q-card-section class="q-gutter-y-sm">
        <div v-if="suggestions.length" data-guide-id="interp-suggestions">
          <div class="text-caption text-grey-7">{{ $tr('Шаблони за значенням і прапорцем (клік — вставити)') }}</div>
          <q-chip v-for="t in suggestions" :key="t.id" clickable dense color="blue-1" text-color="primary" :label="t.title" :data-testid="`interpTemplate-${t.id}`" @click="useTemplate(t)" />
        </div>
        <q-input v-model="text" type="textarea" autogrow outlined :label="$tr('Текст інтерпретації')" maxlength="4000" counter data-guide-id="interp-text" data-testid="interpretationText" />
        <q-toggle v-model="forOrder" dense :label="$tr('Загальний висновок до замовлення')" data-testid="interpretationOrderToggle" />
        <div v-if="released" class="text-orange-9 text-caption">{{ $tr('Замовлення вже видано: зміна створить виправлений бланк із позначкою «ВИПРАВЛЕНО».') }}</div>
        <div v-if="error" class="text-negative">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-guide-id="interp-save" data-testid="interpretationSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
export default {
  name: 'InterpretationDialog',
  props: { value: Boolean, row: { type: Object, default: null } },
  data () { return { text: '', templateId: null, suggestions: [], forOrder: false, saving: false, error: '' }; },
  computed: { released () { return !!(this.row && this.row.orderStatus === 'RELEASED'); } },
  methods: {
    async onShow () {
      this.error = ''; this.templateId = null; this.forOrder = false; this.text = '';
      if (!this.row) return;
      try {
        const [list, sugg] = await Promise.all([this.$api.interpretations(this.row.orderId), this.$api.interpretationSuggestions(this.row.orderTestId)]);
        const mine = (list.tests || []).find(t => t.orderTestId === this.row.orderTestId);
        this.text = mine ? mine.text : '';
        this.suggestions = sugg.templates || [];
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося завантажити'); }
    },
    useTemplate (t) { this.text = t.text; this.templateId = t.id; },
    async save () {
      this.saving = true; this.error = '';
      try {
        const body = { text: this.text, templateId: this.templateId };
        if (this.forOrder) await this.$api.saveOrderInterpretation(this.row.orderId, body);
        else await this.$api.saveResultInterpretation(this.row.orderTestId, body);
        this.$q.notify({ type: 'positive', message: _tr('Інтерпретацію збережено') });
        this.$emit('saved');
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти'); } finally { this.saving = false; }
    }
  }
};
</script>
