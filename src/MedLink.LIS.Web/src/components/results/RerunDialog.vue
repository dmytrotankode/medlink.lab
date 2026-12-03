<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 420px; max-width: 96vw" data-testid="rerunDialog">
      <q-card-section class="row items-center q-pb-none">
        <div class="text-h6">{{ $tr('Повтор: {0}', [row.testName || row.testCode]) }}</div>
        <q-space />
        <q-btn flat round dense icon="close" :disable="busy" v-close-popup />
      </q-card-section>
      <q-card-section>
        <div class="text-body2 q-mb-sm">{{ $tr('Попереднє значення збережеться в історії.') }}</div>
        <q-input v-model="reason" dense outlined autogrow :label="$tr('Причина повтору (необов’язково)')" data-testid="rerunReason" />
        <q-select v-model="methodCode" :options="methodOptions" emit-value map-options clearable dense outlined class="q-mt-sm" :label="$tr('Інша методика для повтору (необов’язково)')" :hint="methodCode ? $tr('Для іншої методики причина обов’язкова') : $tr('Порожньо — методика не змінюється')" data-guide-id="rerun-method" data-testid="rerunMethod" />
        <q-input v-model="dilution" dense outlined type="number" min="1" class="q-mt-sm" :label="$tr('Розведення зразка 1:N (необов’язково)')" :hint="$tr('Порожньо — без розведення')" :rules="[v => v === '' || v === null || Number(v) >= 1 || $tr('Коефіцієнт має бути не менший за 1')]" data-testid="rerunDilution" />
      </q-card-section>
      <q-card-actions align="right">
        <q-btn flat :label="$tr('Скасувати')" :disable="busy" v-close-popup />
        <q-btn color="primary" icon="replay" :label="$tr('Повторити')" :loading="busy" :disable="busy || !valid" data-testid="rerunConfirm" @click="confirm" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { methodOptionsOf } from '../../utils/displayNames';

export default {
  name: 'RerunDialog',
  props: { value: Boolean, row: { type: Object, default: () => ({}) } },
  data () { return { reason: '', dilution: '', methodCode: null, busy: false }; },
  computed: {
    methodOptions () { return methodOptionsOf(this.$store.getters['dictionaries/items']('method-types'), this.row); },
    valid () { return (this.dilution === '' || this.dilution === null || Number(this.dilution) >= 1) && (!this.methodCode || (this.reason || '').trim().length >= 3); }
  },
  watch: { value (v) { if (v) { this.reason = ''; this.dilution = ''; this.methodCode = null; this.busy = false; this.$store.dispatch('dictionaries/load', 'method-types'); } } },
  methods: {
    async confirm () {
      if (this.busy || !this.valid || !this.row.orderTestId) return;
      this.busy = true;
      const factor = this.dilution === '' || this.dilution === null ? null : Number(this.dilution);
      try {
        await this.$api.rerunResult(this.row.orderTestId, { reason: (this.reason || '').trim() || null, dilutionFactor: factor && factor > 1 ? factor : null, methodCode: this.methodCode || null });
        this.$emit('done', { row: this.row, factor: factor && factor > 1 ? factor : null });
        this.$emit('input', false);
      } catch (e) {
        this.$emit('failed', e);
      } finally { this.busy = false; }
    }
  }
};
</script>
