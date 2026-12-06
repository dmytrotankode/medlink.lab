<template>
  <q-btn flat dense no-caps color="grey-8" icon="view_column" :label="$tr('Колонки')" data-testid="benchColumnsMenu">
    <q-menu>
      <div class="q-pa-sm" style="min-width: 260px">
        <div class="text-caption text-grey-7">{{ $tr('Колонки') }}</div>
        <q-checkbox v-for="c in optional" :key="c.value" dense class="full-width" :value="prefs.columns.includes(c.value)" :label="c.label" @input="toggleCol(c.value, $event)" />
        <q-separator class="q-my-sm" />
        <div class="text-caption text-grey-7">{{ $tr('Номер у черзі') }}</div>
        <q-option-group dense inline :value="prefs.queueNumber" :options="[{ value: 'journal', label: $tr('№ журналу') }, { value: 'order', label: $tr('№ направлення') }]" @input="$emit('update', { queueNumber: $event })" />
        <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Порядок показників') }}</div>
        <q-option-group dense inline :value="prefs.order" :options="[{ value: 'attention', label: $tr('Спершу увага') }, { value: 'form', label: $tr('Порядок бланка') }]" @input="$emit('update', { order: $event })" />
        <template v-if="role !== 'doctor'">
          <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Enter у полі') }}</div>
          <q-option-group dense :value="prefs.enterMoves" :options="[{ value: 'nextEmpty', label: $tr('До наступного порожнього') }, { value: 'nextRow', label: $tr('До наступного рядка') }]" @input="$emit('update', { enterMoves: $event })" />
          <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Сканер на цьому ПК') }}</div>
          <q-option-group dense inline :value="scanner.mode" :options="[{ value: 'speed', label: $tr('За швидкістю набору') }, { value: 'prefix', label: $tr('За префіксом') }]" @input="setScanner({ mode: $event })" />
          <q-input v-if="scanner.mode === 'prefix'" dense outlined :value="scanner.prefixCode" :label="$tr('Клавіша префікса')" class="q-mt-xs" @change="setScanner({ prefixCode: $event.target.value })" />
        </template>
      </div>
    </q-menu>
  </q-btn>
</template>

<script>
import { loadScannerSettings, saveScannerSettings } from '../../utils/barcodeScanner';

/** «Колонки»: необов'язкові колонки, номер у черзі, порядок, клавіатура, сканер (рішення 4.2) */
export default {
  name: 'ColumnsMenu',
  props: { prefs: { type: Object, required: true }, role: { type: String, default: 'tech' } },
  data () {
    return {
      scanner: loadScannerSettings(),
      optional: [
        { value: 'norm', label: this.$tr('Норма') },
        { value: 'source', label: this.$tr('Джерело') },
        { value: 'prev', label: this.$tr('Попереднє') },
        { value: 'time', label: this.$tr('Час') }
      ]
    };
  },
  methods: {
    toggleCol (c, on) {
      const cols = this.prefs.columns.filter(x => x !== c);
      if (on) cols.push(c);
      this.$emit('update', { columns: cols });
    },
    setScanner (patch) {
      this.scanner = { ...this.scanner, ...patch };
      saveScannerSettings(this.scanner);
      this.$emit('scanner', this.scanner);
    }
  }
};
</script>
