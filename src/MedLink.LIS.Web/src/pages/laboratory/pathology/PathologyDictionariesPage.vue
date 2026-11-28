<template>
  <div data-testid="pathologyDictionariesPage">
    <page-header :title="$tr('Довідники патоморфології')" icon="fas fa-book-medical" :breadcrumbs="[{ label: $tr('Довідники') }, { label: $tr('Патоморфологія') }]">
      <q-input v-if="!current.crud" v-model="search" dense outlined clearable :placeholder="$tr('Пошук у довіднику')" style="min-width: 220px" data-testid="dictSearch">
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
      <div v-if="canIcdo" class="q-pa-sm"><q-btn data-guide-id="pathdict-icdo-add" unelevated dense no-caps color="primary" icon="add" :label="$tr('Додати код')" data-testid="icdoAdd" @click="openIcdo(null)" /></div>
      <q-table data-guide-id="pathdict-table" :data="rows" :columns="columns" row-key="__k" flat dense :pagination="{ rowsPerPage: 50 }" :loading="loading" wrap-cells :no-data-label="$tr('Нічого не знайдено')" data-testid="icdoTable">
        <template v-if="canIcdo" v-slot:body-cell-actions="p">
          <q-td :props="p" class="text-right">
            <q-btn flat dense size="sm" color="primary" icon="edit" :data-testid="`icdoEdit-${p.row.code}`" @click="openIcdo(p.row)"><q-tooltip>{{ $tr('Змінити назву') }}</q-tooltip></q-btn>
            <q-btn flat dense size="sm" color="negative" icon="delete" :data-testid="`icdoDel-${p.row.code}`" @click="delIcdo(p.row)"><q-tooltip>{{ $tr('Видалити (лише код, не використаний у висновках)') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
      <div class="text-caption text-grey-7 q-pa-sm">{{ $tr('Класифікатор МКХ-О: початковий набір постачається із системою; {0}.', [canIcdo ? $tr('ви можете доповнювати його власними кодами, код із висновків видалити не можна') : $tr('доповнює його адміністратор')]) }}</div>
    </div>
    <q-dialog v-model="icdoOpen">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ $tr('{0} МКХ-О ({1})', [icdoEdit ? $tr('Змінити код') : $tr('Додати код'), tab === 'topo' ? $tr('топографія') : $tr('морфологія')]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="icdo.code" dense outlined :readonly="icdoEdit" :label="tab === 'topo' ? $tr('Код (C50 або C50.4) *') : $tr('Код (8500/3) *')" data-testid="icdoCode" />
          <q-input v-model="icdo.name" dense outlined :label="$tr('Назва *')" data-testid="icdoName" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!icdo.code.trim() || !icdo.name.trim()" data-testid="icdoSave" @click="saveIcdo" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import DictionaryCrudTable from '../../dictionaries/DictionaryCrudTable.vue';
import PathologyDevicesTable from './PathologyDevicesTable.vue';
import { getOperationAccessLevel } from '../../../services/securityService';

const COLS = {
  topo: [['code', _tr('Код')], ['name', _tr('Топографія')]],
  morph: [['code', _tr('Код (морфологія / поведінка)')], ['name', _tr('Морфологія')]]
};

export default {
  name: 'PathologyDictionariesPage',
  components: { DictionaryCrudTable, PathologyDevicesTable },
  mixins: [apiMixin],
  data () {
    return {
      dict: {}, tab: 'path-methods', search: '', icdoOpen: false, icdoEdit: false, icdo: { code: '', name: '' },
      allTabs: [
        { name: 'path-methods', label: _tr('Методики та ІГХ'), crud: 'path-methods' },
        { name: 'path-material-types', label: _tr('Типи матеріалу та строки'), crud: 'path-material-types' },
        { name: 'path-fixatives', label: _tr('Фіксатори'), crud: 'path-fixatives' },
        { name: 'path-reject-reasons', label: _tr('Причини відмови'), crud: 'path-reject-reasons' },
        { name: 'path-templates', label: _tr('Шаблони описів'), crud: 'path-templates' },
        { name: 'path-rooms', label: _tr('Приміщення зберігання'), crud: 'path-rooms' },
        { name: 'path-ihc-rules', label: _tr('Правила автозамовлення ІГХ'), crud: 'path-ihc-rules' },
        { name: 'path-cytology', label: _tr('Цитологія'), crud: 'path-cytology' },
        { name: 'path-prices', label: _tr('Тарифи'), crud: 'path-prices' },
        { name: 'path-devices', label: _tr('Пристрої обробки'), custom: 'devices', module: 'pathology_ext', right: 'PathologyJournalRead' },
        { name: 'topo', label: _tr('МКХ-О топографія') },
        { name: 'morph', label: _tr('МКХ-О морфологія') }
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
      const r = await this.callApi(() => this.$api.pathSaveIcdo({ axis: this.axis(), code: this.icdo.code.trim(), name: this.icdo.name.trim() }), { success: _tr('Код МКХ-О збережено') });
      if (r) { this.icdoOpen = false; await this.load(); }
    },
    delIcdo (row) {
      this.$q.dialog({ title: _tr('Видалити код?'), message: _tr('Код {0} буде видалено з довідника. Код, використаний у висновках, видалити не можна.', [row.code]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathDeleteIcdo(this.axis(), row.code), { success: _tr('Код видалено') })) await this.load(); });
    },
    async load () { const d = await this.callApi(() => this.$api.pathDictionaries()); if (d) this.dict = d; }
  }
};
</script>
