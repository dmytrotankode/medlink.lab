<!--
  FR-TL-013 (масове введення): одне значення зі словника (або число для показників без критичних меж) для обраних рядків одного показника.
  FR-TL-014 (потокове введення): скануйте штрихкод пробірки — відкриваються її показники за обраним набором, Enter/Tab переходять далі.
-->
<template>
  <q-dialog :value="value" @input="$emit('input', $event)" @show="onShow">
    <q-card style="min-width: 520px; max-width: 96vw" data-testid="bulkDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ mode === 'scan' ? $tr('Потокове введення за штрихкодом') : $tr('Масове введення ({0})', [items.length]) }}</div>
        <q-space /><q-btn flat round dense icon="close" :aria-label="$tr('Закрити')" v-close-popup />
      </q-card-section>

      <q-card-section v-if="mode === 'bulk'" class="q-gutter-y-sm">
        <div class="text-caption text-grey-7">{{ $tr('Показник:') }} <b>{{ testCode || $tr('різні показники — виберіть рядки одного показника') }}</b></div>
        <q-select v-if="dict.length" v-model="shortCode" :options="dict" option-value="shortCode" option-label="label" emit-value map-options outlined dense :label="$tr('Значення зі словника')" data-guide-id="bulk-value" data-testid="bulkDictValue" />
        <q-input v-else v-model="numeric" outlined dense :label="$tr('Числове значення')" data-testid="bulkNumeric" />
        <div v-if="error" class="text-negative" data-testid="bulkError">{{ error }}</div>
      </q-card-section>

      <q-card-section v-else class="q-gutter-y-sm">
        <q-input ref="barcode" v-model="barcode" outlined dense autofocus :label="$tr('Штрихкод пробірки')" data-guide-id="scan-barcode" data-testid="scanBarcode" @keydown.enter.prevent="scan" />
        <q-input v-model="codes" outlined dense :label="$tr('Набір показників (через кому)')" :hint="$tr('Порожньо — усі показники пробірки')" data-testid="scanCodes" />
        <div v-if="scanned" data-testid="scanResult">
          <div class="text-caption text-grey-7">{{ scanned.orderNumber }} · {{ scanned.patientName }}</div>
          <div v-for="r in scanned.rows" :key="r.orderTestId" class="row items-center q-my-xs">
            <div class="col-4">{{ r.testCode }}</div>
            <div class="col">
              <q-input v-model="values[r.orderTestId]" dense outlined :disable="r.value !== null && r.value !== undefined && !editable(r)" :placeholder="r.value === null ? $tr('значення') : String(r.value)" :data-testid="`scanValue-${r.testCode}`" @keydown.enter.prevent="saveOne(r)" />
            </div>
          </div>
          <div v-if="scanned.complete" class="text-positive">{{ $tr('Усі показники пробірки заповнено') }}</div>
        </div>
        <div v-if="error" class="text-negative" data-testid="scanError">{{ error }}</div>
      </q-card-section>

      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Закрити')" v-close-popup />
        <q-btn v-if="mode === 'bulk'" color="primary" icon="done_all" :label="$tr('Встановити значення')" :loading="busy" data-guide-id="bulk-apply" data-testid="bulkApply" @click="apply" />
        <q-btn v-else color="primary" icon="qr_code_scanner" :label="$tr('Знайти')" :loading="busy" data-testid="scanFind" @click="scan" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { parseDecimal } from '../../../utils/format';

export default {
  name: 'BulkEntryDialog',
  props: { value: Boolean, mode: { type: String, default: 'bulk' }, items: { type: Array, default: () => [] } },
  data () { return { dict: [], shortCode: null, numeric: '', error: '', busy: false, barcode: '', codes: '', scanned: null, values: {} }; },
  computed: {
    testCode () { const c = Array.from(new Set(this.items.map(i => i.testCode))); return c.length === 1 ? c[0] : null; }
  },
  methods: {
    editable (r) { return ['PENDING', 'RESULTED', 'NEEDS_REVIEW', 'RERUN'].includes(r.status); },
    async onShow () {
      this.error = ''; this.scanned = null; this.shortCode = null; this.numeric = ''; this.dict = [];
      if (this.mode === 'bulk' && this.testCode) {
        try {
          const r = await this.$api.resultDictionary(this.testCode, false);
          this.dict = (r.items || []).map(d => ({ shortCode: d.shortCode, label: `${d.shortCode} — ${d.value}` }));
        } catch (e) { this.dict = []; }
      }
    },
    async apply () {
      this.error = '';
      if (!this.testCode) { this.error = _tr('Оберіть рядки одного показника'); return; }
      const body = { orderTestIds: this.items.map(i => i.orderTestId) };
      if (this.dict.length) { if (!this.shortCode) { this.error = _tr('Оберіть значення'); return; } body.stringValue = this.shortCode; } else {
        const n = parseDecimal(this.numeric);
        if (n === null) { this.error = _tr('Введіть число'); return; }
        body.numericValue = n;
      }
      this.busy = true;
      try {
        const res = await this.$api.resultsBulk(body);
        this.$q.notify({ type: res.failed.length ? 'warning' : 'positive', message: _tr('Записано: {0} з {1}{2}', [res.applied, res.requested, res.failed.length ? (_tr('; помилок:') + ' ') + res.failed.length : '']) });
        this.$emit('done', res);
        if (!res.failed.length) this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося виконати масове введення'); } finally { this.busy = false; }
    },
    async scan () {
      this.error = ''; this.busy = true;
      try {
        this.scanned = await this.$api.resultsScan(this.barcode.trim(), this.codes.split(',').map(c => c.trim()).filter(Boolean));
        this.values = {};
      } catch (e) { this.scanned = null; this.error = e.userMessage || _tr('Пробірку не знайдено'); } finally { this.busy = false; }
    },
    async saveOne (r) {
      const text = String(this.values[r.orderTestId] || '').trim();
      if (!text) return;
      try {
        const n = parseDecimal(text);
        await this.$api.saveResult(r.orderTestId, n === null ? { stringValue: text } : { numericValue: n });
        this.$emit('done', {});
        await this.scan();
        this.$nextTick(() => { const next = this.scanned && this.scanned.firstEmptyOrderTestId; if (!next) { this.barcode = ''; this.$nextTick(() => this.$refs.barcode && this.$refs.barcode.focus()); } });
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти'); }
    }
  }
};
</script>
