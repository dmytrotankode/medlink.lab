<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 520px; max-width: 96vw" data-testid="resultEditor">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="edit_note" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Результат: {0}', [row.testName || row.testCode]) }}</div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section>
        <div class="row q-col-gutter-sm text-caption text-grey-8 q-mb-sm">
          <div class="col-6">{{ $tr('Пацієнт:') }} <b>{{ row.patientName || '—' }}</b> {{ row.patientAgeGender ? `(${row.patientAgeGender})` : '' }}</div>
          <div class="col-6">{{ $tr('Штрихкод:') }} <b class="mono">{{ row.barcode || '—' }}</b></div>
          <div class="col-6">{{ $tr('Норма:') }} <b>{{ reference }}</b> {{ row.unit | unit }}</div>
          <div class="col-6" v-if="row.previousValue !== undefined && row.previousValue !== null">{{ $tr('Попередній:') }} <b>{{ row.previousValue | num }}</b> ({{ row.previousAt | datetime }})</div>
          <div class="col-12" v-if="row.isLockedOut"><q-badge color="purple-6" icon="lock">{{ $tr('Аналізатор заблоковано за ВКЯ — автоверифікація недоступна') }}</q-badge></div>
        </div>

        <!-- Структурований протокол (патогістологія / цитологія) -->
        <div v-if="isReport" data-testid="reportEditor">
          <div v-if="templates.length" class="row justify-end q-mb-xs">
            <q-btn flat dense no-caps color="primary" icon="library_books" :label="$tr('Шаблони висновку')" data-testid="reportTemplates">
              <q-menu auto-close style="min-width: 280px; max-width: 420px">
                <q-list dense separator style="max-height: 320px; overflow: auto">
                  <q-item v-for="t in templates" :key="t.id" clickable @click="applyTemplate(t)">
                    <q-item-section>
                      <q-item-label>{{ t.name }}</q-item-label>
                      <q-item-label caption lines="2">{{ t.text }}</q-item-label>
                    </q-item-section>
                  </q-item>
                </q-list>
              </q-menu>
            </q-btn>
          </div>
          <q-input v-model="report.macroDescription" type="textarea" outlined dense autogrow :label="$tr('Макроскопічний опис')" class="q-mb-sm" autofocus />
          <q-input v-model="report.microDescription" type="textarea" outlined dense autogrow :label="$tr('Мікроскопічний опис')" class="q-mb-sm" data-testid="reportMicro" />
          <q-input v-model="report.conclusion" type="textarea" outlined dense autogrow input-style="min-height: 72px" :label="$tr('Висновок *')" class="q-mb-sm" data-testid="reportConclusion" :rules="[v => !!(v && v.trim()) || $tr('Висновок обов’язковий')]" />
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="report.icd10Code" outlined dense :label="$tr('Код МКХ-10 / МКХ-О')" /></div>
            <div class="col-6"><q-input v-model="report.recommendation" type="textarea" autogrow outlined dense :label="$tr('Рекомендації')" /></div>
          </div>
        </div>
        <q-select
          v-else-if="isDropdown"
          v-model="stringValue"
          outlined dense
          :label="$tr('Значення (якісний результат)')"
          :options="dropdownOptions"
          data-testid="resultDropdown"
          autofocus
        />
        <q-input
          v-else-if="isText"
          v-model="stringValue"
          outlined dense autogrow
          :label="$tr('Текстовий результат')"
          data-testid="resultText"
          autofocus
          @keydown.enter.exact.prevent="save"
          @keydown.esc="$emit('input', false)"
        />
        <q-input
          v-else
          v-model="numericInput"
          outlined dense
          :label="$tr('Числове значення{0}', [row.unit ? ', ' + unitText(row.unit) : ''])"
          inputmode="decimal"
          :hint="livePreview"
          data-testid="resultNumeric"
          autofocus
          :input-class="liveClass"
          @keydown.enter.exact.prevent="save"
          @keydown.esc="$emit('input', false)"
        >
          <template v-slot:append><flag-marker :flag="liveFlag" /></template>
        </q-input>

        <q-select v-model="methodCode" :options="methodOptions" emit-value map-options clearable outlined dense class="q-mt-sm" :label="$tr('Методика')" :hint="autoMethodName ? ($tr('Автовизначена:') + ' ') + autoMethodName : $tr('Автовизначення за показником і приладом')" data-guide-id="result-method" data-testid="resultMethod" />
        <q-input v-if="methodChanged" v-model="methodReason" outlined dense :label="$tr('Причина зміни методики *')" class="q-mt-sm" data-testid="resultMethodReason" />
        <q-input v-model="comment" outlined dense autogrow :label="$tr('Коментар оператора')" class="q-mt-sm" data-testid="resultComment" />
        <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" :disable="!canSave || !methodOk" data-testid="resultSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { parseDecimal, referenceDisplay, formatNumber, formatUnit } from '../../utils/format';
import { methodOptionsOf } from '../../utils/displayNames';

export default {
  name: 'ResultEditorDialog',
  props: {
    value: Boolean,
    row: { type: Object, default: () => ({}) }
  },
  data () {
    return { methodCode: null, methodReason: '', autoMethod: null, numericInput: '', stringValue: null, comment: '', saving: false, error: '', templates: [], report: { macroDescription: '', microDescription: '', conclusion: '', icd10Code: '', recommendation: '' } };
  },
  computed: {
    methodOptions () { return methodOptionsOf(this.$store.getters['dictionaries/items']('method-types'), this.row); },
    autoMethodName () { return this.autoMethod ? (this.row.methodName || (this.methodOptions.find(o => o.value === this.autoMethod) || {}).label || '') : ''; },
    methodChanged () { return !!this.methodCode && this.methodCode !== (this.autoMethod || null); },
    isReport () {
      if (this.resultType === 'REPORT') return true;
      const cat = ((this.row.category || this.row.section || (this.testDef && this.testDef.category)) || '').toLowerCase();
      return /патог|гістол|цитол|histo|cytol|patho/.test(cat);
    },
    testDef () {
      const tests = this.$store.getters['dictionaries/items']('tests');
      return tests.find(t => t.code === this.row.testCode || t.id === this.row.testId) || null;
    },
    resultType () { return this.row.resultType || (this.testDef && this.testDef.resultType) || 'NUMERIC'; },
    isDropdown () { return this.resultType === 'DROPDOWN'; },
    isText () { return this.resultType === 'TEXT'; },
    dropdownOptions () { return this.row.dropdownOptions || (this.testDef && this.testDef.dropdownOptions) || [_tr('Позитивний'), _tr('Негативний'), _tr('Сумнівний')]; },
    reference () { return referenceDisplay(this.row) || '—'; },
    numericValue () { return parseDecimal(this.numericInput); },
    liveFlag () {
      const v = this.numericValue;
      if (v === null) return 'NONE';
      const r = this.row;
      if (r.critLow !== null && r.critLow !== undefined && v <= r.critLow) return 'CRIT_LOW';
      if (r.critHigh !== null && r.critHigh !== undefined && v >= r.critHigh) return 'CRIT_HIGH';
      if (r.normLow !== null && r.normLow !== undefined && v < r.normLow) return 'LOW';
      if (r.normHigh !== null && r.normHigh !== undefined && v > r.normHigh) return 'HIGH';
      if (r.normLow === undefined && r.normHigh === undefined) return 'NONE';
      return 'NORMAL';
    },
    liveClass () {
      return { CRIT_LOW: 'text-negative text-weight-bold', CRIT_HIGH: 'text-negative text-weight-bold', LOW: 'text-orange-9 text-weight-bold', HIGH: 'text-orange-9 text-weight-bold', NORMAL: 'text-green-8' }[this.liveFlag] || '';
    },
    livePreview () {
      if (this.numericValue === null) return _tr('Введіть число (кома або крапка)');
      const prev = this.row.previousValue;
      if (prev !== null && prev !== undefined && Number(prev) !== 0) {
        const d = (this.numericValue - Number(prev)) / Number(prev) * 100;
        return _tr('Δ до попереднього: {0}{1}%', [d > 0 ? '+' : '', formatNumber(d, 1)]);
      }
      return '';
    },
    canSave () {
      if (this.isReport) return !!(this.report.conclusion && this.report.conclusion.trim());
      if (this.isDropdown || this.isText) return !!(this.stringValue && String(this.stringValue).trim());
      return this.numericValue !== null;
    },
    methodOk () { return !this.methodChanged || (this.methodReason || '').trim().length >= 3; }
  },
  watch: {
    value (v) {
      if (v) {
        this.error = '';
        this.comment = this.row.operatorComment || this.row.comment || '';
        this.numericInput = this.row.value !== null && this.row.value !== undefined && !isNaN(Number(this.row.value)) ? String(this.row.value).replace('.', ',') : '';
        this.stringValue = this.row.stringValue || (isNaN(Number(this.row.value)) ? this.row.value : null) || null;
        const rt = this.row.reportText || this.row.report;
        const parsed = typeof rt === 'string' ? (() => { try { return JSON.parse(rt); } catch (e) { return { conclusion: rt }; } })() : (rt || {});
        this.report = { macroDescription: '', microDescription: '', conclusion: '', icd10Code: '', recommendation: '', ...parsed };
        this.$store.dispatch('dictionaries/load', 'tests');
        this.$store.dispatch('dictionaries/load', 'method-types');
        this.loadTemplates();
        this.autoMethod = this.row.methodCode || null; this.methodCode = this.row.methodCode || null; this.methodReason = '';
      }
    }
  },
  methods: {
    unitText (u) { return formatUnit(u); },
    /** Шаблони фраз із розділу «Шаблони висновку» для послуги рядка (і загальні); без права або без шаблонів кнопки немає */
    async loadTemplates () {
      this.templates = [];
      if (!this.isReport) return;
      try {
        const res = await this.$api.conclusionTemplates({ profileId: this.row.profileId || undefined });
        this.templates = Array.isArray(res) ? res : (res && res.items) || [];
      } catch (e) { this.templates = []; }
    },
    /** Додає текст шаблону до висновку з нового рядка */
    applyTemplate (t) {
      const cur = (this.report.conclusion || '').trimEnd();
      this.report.conclusion = cur ? cur + String.fromCharCode(10) + t.text : t.text;
    },
    async save () {
      if (!this.canSave) return;
      this.saving = true;
      this.error = '';
      const body = { comment: this.comment || null };
      if (this.isReport) {
        const r = this.report;
        body.reportText = JSON.stringify(r); // сервер зберігає протокол рядком JSON
        body.stringValue = [r.macroDescription && _tr('Макроскопічно: {0}', [r.macroDescription]), r.microDescription && _tr('Мікроскопічно: {0}', [r.microDescription]), _tr('Висновок: {0}', [r.conclusion]), r.icd10Code && _tr('МКХ: {0}', [r.icd10Code]), r.recommendation && _tr('Рекомендації: {0}', [r.recommendation])].filter(Boolean).join('\n');
      } else if (this.isDropdown || this.isText) body.stringValue = this.stringValue;
      else body.numericValue = this.numericValue;
      if (this.methodChanged) { body.methodCode = this.methodCode; body.methodReason = this.methodReason; }
      try {
        const res = await this.$api.saveResult(this.row.orderTestId || this.row.id, body);
        this.$q.notify({ type: 'positive', message: _tr('Результат збережено') });
        this.$emit('saved', res);
        this.$emit('input', false);
      } catch (e) {
        this.error = e.userMessage || _tr('Не вдалося зберегти результат');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>
