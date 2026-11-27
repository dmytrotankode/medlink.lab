<template>
  <div data-testid="pathologyDictionariesPage">
    <page-header title="Довідники патоморфології" icon="fas fa-book-medical" :breadcrumbs="[{ label: 'Довідники' }, { label: 'Патоморфологія' }]">
      <q-input v-if="!current.crud" v-model="search" dense outlined clearable placeholder="Пошук у довіднику" style="min-width: 220px" data-testid="dictSearch">
        <template v-slot:prepend><q-icon name="search" /></template>
      </q-input>
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />
    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm" outside-arrows mobile-arrows>
      <q-tab v-for="t in tabs" :key="t.name" :data-guide-id="`pathdict-tab-${t.custom || t.name}`" :name="t.name" :label="t.label" :data-testid="`pathTab-${t.name}`" />
    </q-tabs>
    <dictionary-crud-table v-if="current.crud" :key="current.crud" :name="current.crud" />
    <pathology-devices-table v-else-if="current.custom === 'devices'" />
    <div v-else class="medlink-card">
      <div v-if="canIcdo" class="q-pa-sm"><q-btn data-guide-id="pathdict-icdo-add" unelevated dense no-caps color="primary" icon="add" label="Додати код" data-testid="icdoAdd" @click="openIcdo(null)" /></div>
      <q-table data-guide-id="pathdict-table" :data="rows" :columns="columns" row-key="__k" flat dense :pagination="{ rowsPerPage: 50 }" :loading="loading" wrap-cells no-data-label="Нічого не знайдено" data-testid="icdoTable">
        <template v-if="canIcdo" v-slot:body-cell-actions="p">
          <q-td :props="p" class="text-right">
            <q-btn flat dense size="sm" color="primary" icon="edit" :data-testid="`icdoEdit-${p.row.code}`" @click="openIcdo(p.row)"><q-tooltip>Змінити назву</q-tooltip></q-btn>
            <q-btn flat dense size="sm" color="negative" icon="delete" :data-testid="`icdoDel-${p.row.code}`" @click="delIcdo(p.row)"><q-tooltip>Видалити (лише код, не використаний у висновках)</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
      <div class="text-caption text-grey-7 q-pa-sm">Класифікатор МКХ-О: початковий набір постачається із системою; {{ canIcdo ? 'ви можете доповнювати його власними кодами, код із висновків видалити не можна' : 'доповнює його адміністратор' }}.</div>
    </div>
    <q-dialog v-model="icdoOpen">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ icdoEdit ? 'Змінити код' : 'Додати код' }} МКХ-О ({{ tab === 'topo' ? 'топографія' : 'морфологія' }})</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="icdo.code" dense outlined :readonly="icdoEdit" :label="tab === 'topo' ? 'Код (C50 або C50.4) *' : 'Код (8500/3) *'" data-testid="icdoCode" />
          <q-input v-model="icdo.name" dense outlined label="Назва *" data-testid="icdoName" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn unelevated color="primary" label="Зберегти" :disable="!icdo.code.trim() || !icdo.name.trim()" data-testid="icdoSave" @click="saveIcdo" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import DictionaryCrudTable from '../../dictionaries/DictionaryCrudTable.vue';
import PathologyDevicesTable from './PathologyDevicesTable.vue';
import { getOperationAccessLevel } from '../../../services/securityService';

const COLS = {
  topo: [['code', 'Код'], ['name', 'Топографія']],
  morph: [['code', 'Код (морфологія / поведінка)'], ['name', 'Морфологія']]
};

export default {
  name: 'PathologyDictionariesPage',
  components: { DictionaryCrudTable, PathologyDevicesTable },
  mixins: [apiMixin],
  data () {
    return {
      dict: {}, tab: 'path-methods', search: '', icdoOpen: false, icdoEdit: false, icdo: { code: '', name: '' },
      allTabs: [
        { name: 'path-methods', label: 'Методики та ІГХ', crud: 'path-methods' },
        { name: 'path-material-types', label: 'Типи матеріалу та строки', crud: 'path-material-types' },
        { name: 'path-fixatives', label: 'Фіксатори', crud: 'path-fixatives' },
        { name: 'path-reject-reasons', label: 'Причини відмови', crud: 'path-reject-reasons' },
        { name: 'path-templates', label: 'Шаблони описів', crud: 'path-templates' },
        { name: 'path-rooms', label: 'Приміщення зберігання', crud: 'path-rooms' },
        { name: 'path-ihc-rules', label: 'Правила автозамовлення ІГХ', crud: 'path-ihc-rules' },
        { name: 'path-cytology', label: 'Цитологія', crud: 'path-cytology' },
        { name: 'path-prices', label: 'Тарифи', crud: 'path-prices' },
        { name: 'path-devices', label: 'Пристрої обробки', custom: 'devices', module: 'pathology_ext', right: 'PathologyJournalRead' },
        { name: 'topo', label: 'МКХ-О топографія' },
        { name: 'morph', label: 'МКХ-О морфологія' }
      ]
    };
  },
  computed: {
    tabs () {
      const m = this.$store.getters['context/modules'];
      const rights = this.$store.state.context.rights;
      return this.allTabs.filter(t => (!t.module || !m || m[t.module] !== false) && (!t.right || getOperationAccessLevel(rights, t.right) > 0));
    },
    current () { return this.tabs.find(t => t.name === this.tab) || {}; },
    canIcdo () { return getOperationAccessLevel(this.$store.state.context.rights, 'PathologyIcdoEdit') > 0; },
    columns () {
      const cols = (COLS[this.tab] || []).map(([k, l]) => ({ name: k, label: l, field: k, align: 'left' }));
      return this.canIcdo ? [...cols, { name: 'actions', label: '', field: 'code', align: 'right' }] : cols;
    },
    rows () {
      const q = (this.search || '').trim().toLowerCase();
      let list = (this.dict[this.tab] || []).map(r => ({ ...r }));
      if (q) list = list.filter(r => Object.keys(r).some(k => String(r[k] === null || r[k] === undefined ? '' : r[k]).toLowerCase().includes(q)));
      return list.map((r, i) => ({ ...r, __k: i }));
    }
  },
  created () { this.load(); },
  methods: {
    axis () { return this.tab === 'topo' ? 'TOPO' : 'MORPH'; },
    openIcdo (row) { this.icdoEdit = !!row; this.icdo = row ? { code: row.code, name: row.name } : { code: '', name: '' }; this.icdoOpen = true; },
    async saveIcdo () {
      const r = await this.callApi(() => this.$api.pathSaveIcdo({ axis: this.axis(), code: this.icdo.code.trim(), name: this.icdo.name.trim() }), { success: 'Код МКХ-О збережено' });
      if (r) { this.icdoOpen = false; await this.load(); }
    },
    delIcdo (row) {
      this.$q.dialog({ title: 'Видалити код?', message: `Код ${row.code} буде видалено з довідника. Код, використаний у висновках, видалити не можна.`, cancel: { label: 'Скасувати', flat: true }, ok: { label: 'Видалити', color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathDeleteIcdo(this.axis(), row.code), { success: 'Код видалено' })) await this.load(); });
    },
    async load () { const d = await this.callApi(() => this.$api.pathDictionaries()); if (d) this.dict = d; }
  }
};
</script>
