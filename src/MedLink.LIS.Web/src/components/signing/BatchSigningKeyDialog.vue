<template>
  <q-dialog id="batch-signing-key-dialog" persistent :value="visibleDialog">
    <q-card style="width: 700px; max-width: 80vw;" data-testid="batchSigningKeyDialog">
      <q-toolbar>
        <q-toolbar-title class="q-ml-md">{{ $tr('Ідентифікація за цифровим підписом') }}</q-toolbar-title>
      </q-toolbar>
      <q-card-section>
        <q-tabs v-model="keyValue" dense class="text-grey" active-color="primary" indicator-color="primary" inline narrow-indicator align="justify">
          <q-tab v-for="tab in tabs" :key="tab.name" :name="tab.name" :label="tab.label" :icon="tab.icon" :data-testid="`batchSigningTab-${tab.name}`" />
        </q-tabs>
        <q-separator />
        <q-tab-panels v-model="keyValue" animated transition-prev="jump-up" transition-next="jump-down">
          <q-tab-panel name="file">
            <batch-signing-with-file @keyReady="onKeyReady" @cancel="onCancelled" />
          </q-tab-panel>
          <q-tab-panel name="flashDrive">
            <batch-signing-with-key @keyReady="onKeyReady" @cancel="onCancelled" />
          </q-tab-panel>
          <q-tab-panel name="vidget">
            <batch-signing-with-widget v-if="keyValue === 'vidget'" @keyReady="onKeyReady" @cancel="onCancelled" />
          </q-tab-panel>
        </q-tab-panels>
      </q-card-section>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import BatchSigningWithFile from './BatchSigningWithFile.vue';
import BatchSigningWithKey from './BatchSigningWithKey.vue';
import BatchSigningWithWidget from './BatchSigningWithWidget.vue';

export default {
  name: 'BatchSigningKeyDialog',
  components: { BatchSigningWithFile, BatchSigningWithKey, BatchSigningWithWidget },
  props: { visibleDialog: { type: Boolean, default: false } },
  data () {
    return {
      keyValue: 'file',
      tabs: [
        { name: 'file', label: _tr('Файловий носій'), icon: 'fas fa-file' },
        { name: 'flashDrive', label: _tr('Апаратний ключ'), icon: 'vpn_key' },
        { name: 'vidget', label: _tr('Віджет IIT'), icon: 'fas fa-key' }
      ]
    };
  },
  methods: {
    onKeyReady (payload) { this.$emit('keyReady', payload); },
    onCancelled () { this.$emit('closeDialog'); }
  }
};
</script>
