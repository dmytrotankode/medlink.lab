<template>
  <q-dialog :value="value" @input="$emit('input', $event)" @show="load">
    <q-card style="min-width: 560px; max-width: 96vw" data-testid="regNumberHistoryDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="history" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Історія номерів') }} · {{ entry && entry.regNumber }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section>
        <q-table :data="items" :columns="columns" row-key="id" dense flat hide-bottom :loading="loading" :no-data-label="$tr('Номер не змінювався')" data-testid="regNumberHistoryTable" />
      </q-card-section>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import regNumberApi from '../../services/regNumberApi';

/** Історія номера запису журналу: було → стало, хто, коли, причина. */
export default {
  name: 'RegNumberHistory',
  props: { value: Boolean, entry: { type: Object, default: null } },
  data () {
    return {
      items: [], loading: false,
      columns: [
        { name: 'changedAt', label: _tr('Коли'), field: 'changedAt', align: 'left', format: v => v ? new Date(v).toLocaleString('uk-UA', { dateStyle: 'short', timeStyle: 'short' }) : '' },
        { name: 'oldNumber', label: _tr('Було'), field: 'oldNumber', align: 'left' },
        { name: 'newNumber', label: _tr('Стало'), field: 'newNumber', align: 'left' },
        { name: 'changedByName', label: _tr('Хто'), field: 'changedByName', align: 'left' },
        { name: 'reason', label: _tr('Причина'), field: r => [r.reasonName, r.reasonText].filter(Boolean).join(': '), align: 'left' }
      ]
    };
  },
  methods: {
    async load () {
      if (!this.entry) return;
      this.loading = true;
      try { this.items = await regNumberApi.history(this.entry.id); } catch (e) { this.items = []; } finally { this.loading = false; }
    }
  }
};
</script>
