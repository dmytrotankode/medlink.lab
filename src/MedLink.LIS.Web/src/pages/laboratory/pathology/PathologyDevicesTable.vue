<template>
  <div class="medlink-card" data-testid="pathDevicesTable">
    <div class="row items-center q-pa-sm">
      <div class="text-weight-bold">Пристрої обробки</div>
      <q-space />
      <q-btn data-guide-id="pathdict-device-add" unelevated color="primary" icon="add" label="Додати пристрій" :disable="!canEdit" data-testid="deviceAdd" @click="open(null)"><q-tooltip v-if="!canEdit">{{ noRight }}</q-tooltip></q-btn>
    </div>
    <q-table data-guide-id="pathdict-device-table" :data="rows" :columns="columns" row-key="id" flat dense :pagination="{ rowsPerPage: 50 }" :loading="loading" no-data-label="Пристроїв ще немає">
      <template v-slot:body-cell-isActive="p"><q-td :props="p"><q-badge :color="p.row.isActive ? 'positive' : 'grey-6'" :label="p.row.isActive ? 'працює' : 'виведено'" /></q-td></template>
      <template v-slot:body-cell-actions="p"><q-td :props="p"><q-btn flat dense no-caps size="sm" color="primary" icon="edit" label="Змінити" :disable="!canEdit" :data-testid="`deviceEdit-${p.row.code}`" @click="open(p.row)" /></q-td></template>
    </q-table>
    <q-dialog v-model="dlg">
      <q-card style="min-width: 440px" data-testid="deviceDialog">
        <q-card-section class="text-h6">{{ form.id ? 'Пристрій' : 'Новий пристрій' }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="form.code" dense outlined autofocus label="Код *" maxlength="32" data-testid="deviceCode" />
          <q-input v-model="form.name" dense outlined label="Назва *" data-testid="deviceName" />
          <q-select v-model="form.kind" dense outlined emit-value map-options :options="kindOptions" label="Вид *" />
          <q-toggle v-if="form.id" v-model="form.isActive" label="Працює (вимкнений не приймається при скануванні)" data-testid="deviceActive" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn unelevated color="primary" label="Зберегти" :disable="!form.code.trim() || !form.name.trim()" data-testid="deviceSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';

const KINDS = [['PROCESSOR', 'Гістопроцесор'], ['EMBEDDER', 'Станція заливки'], ['MICROTOME', 'Мікротом'], ['STAINER', 'Автомат фарбування'], ['OTHER', 'Інший']];

export default {
  name: 'PathologyDevicesTable',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], loading: false, dlg: false, form: { id: null, code: '', name: '', kind: 'OTHER', isActive: true },
      kindOptions: KINDS.map(([value, label]) => ({ label, value })),
      noRight: 'Немає права «Патоморфологія: Зберегти пристрій обробки»',
      columns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left' }, { name: 'name', label: 'Назва', field: 'name', align: 'left' },
        { name: 'kindLabel', label: 'Вид', field: 'kindLabel', align: 'left' }, { name: 'isActive', label: 'Стан', field: 'isActive', align: 'left' }, { name: 'actions', label: '', field: 'id', align: 'right' }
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
      const r = await this.callApi(() => this.$api.pathSaveDevice(f.id, { code: f.code.trim(), name: f.name.trim(), kind: f.kind, isActive: f.id ? f.isActive : undefined }), { success: 'Пристрій збережено' });
      if (r) { this.dlg = false; await this.load(); }
    }
  }
};
</script>
