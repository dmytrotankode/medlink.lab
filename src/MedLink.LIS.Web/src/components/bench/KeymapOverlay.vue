<template>
  <q-dialog :value="value" @input="$emit('input', $event)">
    <q-card style="width: 640px; max-width: 96vw" data-testid="benchKeymap">
      <q-card-section class="row items-center q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Клавіші') }}</div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-separator />
      <q-card-section class="q-pa-none" style="max-height: 70vh; overflow: auto">
        <q-markup-table dense flat>
          <tbody>
            <tr v-for="(k, i) in items" :key="i">
              <td class="text-grey-7" style="width: 90px">{{ i === 0 || items[i - 1].zone !== k.zone ? $tr(k.zone) : '' }}</td>
              <td style="width: 190px"><span class="bench-kbd">{{ $tr(k.keys) }}</span></td>
              <td>{{ $tr(k.action) }}</td>
            </tr>
          </tbody>
        </q-markup-table>
      </q-card-section>
    </q-card>
  </q-dialog>
</template>

<script>
import { KEYMAP } from '../../utils/benchKeys';

/** F1 — карта клавіш робочого столу й верифікації */
export default {
  name: 'KeymapOverlay',
  props: { value: { type: Boolean, default: false } },
  data () { return { items: KEYMAP }; }
};
</script>

<style>
.bench-kbd { font-family: Consolas, 'Courier New', monospace; font-size: 12px; padding: 1px 5px; border: 1px solid #cfd6df; border-radius: 3px; background: #f8fafc; }
</style>
