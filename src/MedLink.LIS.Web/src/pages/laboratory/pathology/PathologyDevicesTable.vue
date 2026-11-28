<template>
  <div class="medlink-card" data-testid="pathDevicesTable">
    <div class="row items-center q-pa-sm">
      <div class="text-weight-bold">{{ $tr('Пристрої обробки') }}</div>
      <q-space />
      <q-btn data-guide-id="pathdict-device-add" unelevated color="primary" icon="add" :label="$tr('Додати пристрій')" :disable="!canEdit" data-testid="deviceAdd" @click="open(null)"><q-tooltip v-if="!canEdit">{{ noRight }}</q-tooltip></q-btn>
    </div>
    <q-table data-guide-id="pathdict-device-table" :data="rows" :columns="columns" row-key="id" flat dense :pagination="{ rowsPerPage: 50 }" :loading="loading" :no-data-label="$tr('Пристроїв ще немає')">
      <template v-slot:body-cell-isActive="p"><q-td :props="p"><q-badge :color="p.row.isActive ? 'positive' : 'grey-6'" :label="p.row.isActive ? $tr('працює') : $tr('виведено')" /></q-td></template>
      <template v-slot:body-cell-actions="p"><q-td :props="p"><q-btn flat dense no-caps size="sm" color="primary" icon="edit" :label="$tr('Змінити')" :disable="!canEdit" :data-testid="`deviceEdit-${p.row.code}`" @click="open(p.row)" /></q-td></template>
    </q-table>
    <q-dialog v-model="dlg">
      <q-card style="min-width: 440px" data-testid="deviceDialog">
        <q-card-section class="text-h6">{{ form.id ? $tr('Пристрій') : $tr('Новий пристрій') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="form.code" dense outlined autofocus :label="$tr('Код *')" maxlength="32" data-testid="deviceCode" />
          <q-input v-model="form.name" dense outlined :label="$tr('Назва *')" data-testid="deviceName" />
          <q-select v-model="form.kind" dense outlined emit-value map-options :options="kindOptions" :label="$tr('Вид *')" />
          <q-toggle v-if="form.id" v-model="form.isActive" :label="$tr('Працює (вимкнений не приймається при скануванні)')" data-testid="deviceActive" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!form.code.trim() || !form.name.trim()" data-testid="deviceSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';

const KINDS = [['PROCESSOR', _tr('Гістопроцесор')], ['EMBEDDER', _tr('Станція заливки')], ['MICROTOME', _tr('Мікротом')], ['STAINER', _tr('Автомат фарбування')], ['OTHER', _tr('Інший')]];

export default {
  name: 'PathologyDevicesTable',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], loading: false, dlg: false, form: { id: null, code: '', name: '', kind: 'OTHER', isActive: true },
      kindOptions: KINDS.map(([value, label]) => ({ label, value })),
      noRight: _tr('Немає права «Патоморфологія: Зберегти пристрій обробки»'),
      columns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left' }, { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'kindLabel', label: _tr('Вид'), field: 'kindLabel', align: 'left' }, { name: 'isActive', label: _tr('Стан'), field: 'isActive', align: 'left' }, { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  computed: {
    canEdit () { return getOperationAccessLevel(this.$store.state.context.rights, 'PathologyDeviceEdit') > 0; }
  },
  created () { this.load(); },
  methods: {
    async load () { this.loading = true; try { const r = await this.callApi(() => this.$api.pathDevices(true)); if (r) this.rows = r; } finally { this.loading = false; } },
    open (row) { this.form = row ? { id: row.id, code: row.code, name: row.name, kind: row.kind, isActive: row.isActive } : { id: null, code: '', name: '', kind: 'OTHER', isActive: true }; this.dlg = true; },
    async save () {
      const f = this.form;
      const r = await this.callApi(() => this.$api.pathSaveDevice(f.id, { code: f.code.trim(), name: f.name.trim(), kind: f.kind, isActive: f.id ? f.isActive : undefined }), { success: _tr('Пристрій збережено') });
      if (r) { this.dlg = false; await this.load(); }
    }
  }
};
</script>
