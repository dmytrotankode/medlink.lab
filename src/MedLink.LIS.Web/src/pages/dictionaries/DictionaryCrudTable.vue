<template>
  <div class="dictionary-crud" :data-testid="`dict-${name}`">
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-4"><q-input v-model="search" dense outlined clearable :placeholder="$tr('Пошук…')" data-testid="dictSearch"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
      <div class="col-6 col-md-3"><q-toggle data-guide-id="dicttests-active" v-model="onlyActive" :label="$tr('Тільки активні')" color="primary" /></div>
      <div class="col-6 col-md-5 row justify-end q-gutter-xs">
        <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
        <table-export-button :columns="columns" :rows="filtered" :title="($tr('Довідник') + ' ') + (schema.title || name)" />
        <q-btn-dropdown outline dense color="grey-8" icon="download" :label="$tr('Експорт')" no-caps data-testid="dictExport">
          <q-list dense>
            <q-item clickable v-close-popup data-testid="dictExportCsv" @click="doExport('csv')"><q-item-section>{{ $tr('Таблиця CSV (Excel)') }}</q-item-section></q-item>
            <q-item clickable v-close-popup data-testid="dictExportJson" @click="doExport('json')"><q-item-section>{{ $tr('Файл JSON') }}</q-item-section></q-item>
          </q-list>
        </q-btn-dropdown>
        <q-btn data-guide-id="dicttests-import" v-if="allowImport && canImport" outline dense color="grey-8" icon="upload_file" :label="$tr('Імпорт')" data-testid="dictImport" @click="openImport" />
        <q-toggle v-if="name === 'employees' && assignableRoles.length" v-model="onlyNoRole" :label="$tr('Без ролі ({0})', [noRoleCount])" color="negative" data-testid="dictNoRole" />
        <q-btn v-if="name !== 'employees' || assignableRoles.length" unelevated dense color="primary" icon="add" :label="$tr('Створити')" data-testid="dictCreate" @click="openForm(null)" />
      </div>
    </div>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card">
      <q-table data-guide-id="pathdict-table" :data="filtered" :columns="columns" row-key="id" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100, 0]" :no-data-label="$tr('Записів немає')" data-testid="dictTable" @row-click="(e, row) => openView(row)" class="cursor-pointer">
        <template v-slot:body-cell="props">
          <q-td :props="props">
            <template v-if="props.col.name === 'colorCode'"><div :style="{ background: props.value || '#ccc', width: '18px', height: '18px', borderRadius: '50%', border: '1px solid #999' }" :title="props.value" /></template>
            <template v-else-if="props.col.name === 'code' && (name === 'tests' || name === 'profiles')"><span class="text-caption text-grey-6">{{ props.value }}</span></template>
            <template v-else-if="props.col.name === 'exchType'"><q-badge color="teal-7" :label="props.value" /></template>
            <template v-else-if="props.col.name === 'labRoles'">{{ roleLabels(props.value) || '—' }}</template>
            <template v-else-if="props.col.name === 'category' && name === 'analyzer-types'">{{ categoryLabel(props.value) }}</template>
            <template v-else-if="typeof props.value === 'boolean'"><q-icon :name="props.value ? 'check_circle' : 'radio_button_unchecked'" :color="props.value ? 'positive' : 'grey-5'" /></template>
            <template v-else-if="props.col.name === 'testCode' && name === 'unit-conversions'">{{ testWithName(props.value) }}</template>
            <template v-else-if="name === 'unit-conversions' && (props.col.name === 'factor' || props.col.name === 'offset')">{{ props.value === null || props.value === undefined ? '—' : String(props.value).replace('.', ',') }}</template>
            <template v-else-if="props.col.name.endsWith('Id')">{{ refLabel(props.col.name, props.value) }}</template>
            <template v-else-if="props.col.name === 'itemsCount'">{{ (props.row.items || []).length }}</template>
            <template v-else-if="props.col.name === 'day'">{{ dayLabel(props.value) }}</template>
            <template v-else-if="selectField(props.col.name)">{{ displayValue(selectField(props.col.name), props.value) }}</template>
            <template v-else>{{ props.value === null || props.value === undefined ? '—' : props.value }}</template>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap" @click.stop>
            <q-btn flat dense round size="sm" icon="visibility" color="grey-8" @click="openView(props.row)"><q-tooltip>{{ $tr('Картка') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="dicttests-edit" v-if="canEdit(props.row)" flat dense round size="sm" icon="edit" color="primary" :data-testid="`edit-${props.row.code || props.row.id}`" @click="openForm(props.row)" />
            <q-btn data-guide-id="dicttests-delete" v-if="canDelete" flat dense round size="sm" icon="delete" color="grey-7" :data-testid="`delete-${props.row.code || props.row.id}`" @click="askDelete(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>

    <dictionary-form-dialog v-model="formOpen" :name="name" :item="active" @saved="load" />

    <q-dialog v-model="viewOpen">
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="dictView">
        <q-card-section class="row items-center bg-grey-8 text-white q-py-sm"><q-icon :name="schema.icon" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ active && (active.name || active.fullName || active.code || active.id) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section v-if="active">
          <q-markup-table dense flat>
            <tbody>
              <tr v-for="f in schema.fields" :key="f.name" v-show="f.type !== 'profileItems'"><td class="text-grey-7" style="width: 40%">{{ f.label }}</td><td>{{ displayValue(f, active[f.name]) }}</td></tr>
              <tr v-if="active.items"><td class="text-grey-7">{{ $tr('Показники') }}</td><td>{{ (active.items || []).map(i => refLabel('testId', i.testId)).join(', ') }}</td></tr>
            </tbody>
          </q-markup-table>
          <div v-if="name === 'tests' && usedIn.length" class="q-mt-sm text-caption">{{ $tr('Використовується у профілях:') }} <b>{{ usedIn.map(p => p.name || p.code).join(', ') }}</b></div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn v-if="active && canEdit(active)" flat color="primary" icon="edit" :label="$tr('Редагувати')" @click="viewOpen = false; openForm(active)" /><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="importOpen">
      <q-card style="min-width: 640px; max-width: 96vw" data-testid="dictImportDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ $tr('Імпорт довідника «{0}»', [schema.title]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <div class="text-caption text-grey-8">
            {{ $tr('Файл CSV (роздільник «;» або «,», перший рядок — назви колонок) або JSON-масив, до {0} рядків. Записи, що вже є в довіднику, оновлюються; порожні клітинки не змінюють значення. Зразок файлу — кнопка «Експорт».', [importLimit]) }}
          </div>
          <q-file v-model="importFile" outlined dense :label="$tr('Файл CSV або JSON')" accept=".json,.csv,.txt" data-testid="dictImportFile" @input="importPreview = null"><template v-slot:prepend><q-icon name="attach_file" /></template></q-file>
          <div class="row q-gutter-sm">
            <q-btn outline color="primary" :label="$tr('Попередній перегляд')" :disable="!importFile" :loading="importing" data-testid="dictImportPreview" @click="runImport(true)" />
            <q-btn color="primary" :label="$tr('Імпортувати')" :disable="!importFile || !importPreview || !importPreview.dryRun || (importPreview.create + importPreview.update) === 0" :loading="importing" data-testid="dictImportRun" @click="runImport(false)" />
          </div>
          <div v-if="importPreview" data-testid="dictImportReport">
            <div class="row q-gutter-xs q-mb-xs">
              <q-badge color="positive" :label="$tr('Буде створено: {0}', [importPreview.create])" />
              <q-badge color="primary" :label="$tr('Буде оновлено: {0}', [importPreview.update])" />
              <q-badge color="grey-7" :label="$tr('Пропущено: {0}', [importPreview.skip])" />
              <q-badge :color="importPreview.error ? 'negative' : 'grey-5'" :label="$tr('З помилками: {0}', [importPreview.error])" />
            </div>
            <div v-if="importPreview.error" class="text-caption text-negative q-mb-xs">{{ $tr('Рядки з помилками не будуть імпортовані; решту можна завантажити.') }}</div>
            <q-markup-table dense flat bordered style="max-height: 280px; overflow: auto">
              <thead><tr><th class="text-left">{{ $tr('Рядок') }}</th><th class="text-left">{{ $tr('Запис') }}</th><th class="text-left">{{ $tr('Дія') }}</th><th class="text-left">{{ $tr('Пояснення') }}</th></tr></thead>
              <tbody>
                <tr v-for="(r, i) in importPreview.rows" :key="i" v-show="importShowAll || r.action !== 'SKIP' || i < 50">
                  <td>{{ r.line }}</td><td>{{ r.key || '—' }}</td>
                  <td><q-badge :color="actionColor(r.action)" :label="actionLabel(r.action)" /></td>
                  <td class="text-caption">{{ r.reason || '' }}</td>
                </tr>
              </tbody>
            </q-markup-table>
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>

    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити запис')" :message="$tr('«{0}» буде переміщено в кошик (Адміністрування → Службові інструменти), звідки його можна відновити; якщо запис уже використовується — його лише деактивовано.', [active && (active.name || active.fullName || active.code)])" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDelete" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import DictionaryFormDialog from './DictionaryFormDialog.vue';
import TableExportButton from '../../components/common/TableExportButton.vue';
import { DICTIONARIES, columnLabel } from './dictionarySchemas';
import { ANALYZER_CATEGORIES, roleLabels } from '../../utils/statuses';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'DictionaryCrudTable',
  mixins: [apiMixin],
  components: { DictionaryFormDialog, TableExportButton },
  props: { name: { type: String, required: true }, allowImport: { type: Boolean, default: true } },
  data () {
    return { items: [], search: '', onlyActive: true, onlyNoRole: false, formOpen: false, viewOpen: false, deleteOpen: false, importOpen: false, active: null, usedIn: [], importFile: null, importPreview: null, importing: false, importShowAll: false, importLimit: 5000, pagination: { rowsPerPage: 25, sortBy: 'name' } };
  },
  computed: {
    schema () { return DICTIONARIES[this.name] || { title: this.name, fields: [], columns: ['code', 'name'], icon: 'list' }; },
    assignableRoles () { return this.$store.state.context.assignableRoles || []; },
    canDelete () { return getOperationAccessLevel(this.$store.state.context.rights, 'DictionaryEntryDelete') > 0; },
    canImport () { return getOperationAccessLevel(this.$store.state.context.rights, 'DictionaryImport') > 0; },
    columns () {
      return [...this.schema.columns.map(c => ({ name: c, label: columnLabel(this.schema, c), field: c === 'itemsCount' ? r => (r.items || []).length : c, align: 'left', sortable: true })), { name: 'actions', label: '', align: 'right' }];
    },
    filtered () {
      const s = (this.search || '').toLowerCase();
      return this.items.filter(i => (!this.onlyActive || i.isActive !== false) && (!this.onlyNoRole || !(i.labRoles || []).length) && (!s || JSON.stringify(i).toLowerCase().includes(s)));
    },
    noRoleCount () {
      return this.name === 'employees' ? this.items.filter(i => !(i.labRoles || []).length).length : 0;
    }
  },
  watch: { name () { this.load(); } },
  created () { this.load(); },
  methods: {
    roleLabels (r) { return roleLabels(r); },
    canEdit () { return this.name !== 'employees' || getOperationAccessLevel(this.$store.state.context.rights, 'EmployeeSave') > 0; },
    testWithName (code) {
      if (!code) return '—';
      const t = this.$store.getters['dictionaries/items']('tests').find(x => x.code === code);
      return t ? `${t.name} (${code})` : code;
    },
    dayLabel (v) { if (!v) return '—'; const d = String(v).slice(0, 10).split('-'); return d.length === 3 ? `${d[2]}.${d[1]}.${d[0]}` : v; },
    categoryLabel (c) { const x = ANALYZER_CATEGORIES.find(a => a.value === c); return x ? x.label : c; },
    refLabel (col, id) {
      if (id === null || id === undefined) return '—';
      const map = { biomaterialTypeId: 'biomaterials', departmentId: 'departments', methodId: 'method-types', antibioticId: 'antibiotics', testId: 'tests', analyzerTypeId: 'analyzer-types', fromUnitId: 'units', toUnitId: 'units' };
      const d = map[col]; if (!d) return id;
      const it = this.$store.getters['dictionaries/byId'](d, id);
      return it ? (it.name || it.fullName || it.code) : id;
    },
    selectField (col) { return (this.schema.fields || []).find(f => f.name === col && f.type === 'select' && Array.isArray(f.options) && typeof f.options[0] === 'object'); },
    displayValue (f, v) {
      if (v === null || v === undefined || v === '') return '—';
      if (f.type === 'toggle') return v ? _tr('так') : _tr('ні');
      if (f.type === 'dict') return this.refLabel(f.name, v) || v;
      if (f.type === 'multiSelect' && f.name === 'labRoles') return roleLabels(v) || '—';
      if (f.type === 'select' && Array.isArray(f.options)) { const o = f.options.find(x => x && x.value === v); if (o) return o.label; }
      if (Array.isArray(v)) return v.join(', ');
      return v;
    },
    async load () {
      const res = await this.callApi(() => this.$api.dictList(this.name, { pageSize: 500 }));
      if (res !== undefined) { this.items = this.asList(res); this.$emit('loaded', this.items); }
      const refs = { biomaterialTypeId: 'biomaterials', departmentId: 'departments', methodId: 'method-types', antibioticId: 'antibiotics', testId: 'tests', fromUnitId: 'units', toUnitId: 'units' };
      const needed = new Set();
      this.schema.columns.forEach(c => { if (refs[c]) needed.add(refs[c]); });
      if (this.name === 'profiles' || this.name === 'unit-conversions') needed.add('tests');
      if (needed.size) this.$store.dispatch('dictionaries/loadMany', [...needed]);
    },
    openForm (item) { this.active = item; this.formOpen = true; },
    async openView (item) {
      this.active = item; this.viewOpen = true; this.usedIn = [];
      if (this.name === 'tests' && item.code) { try { this.usedIn = this.asList(await this.$api.testProfiles(item.code)); } catch (e) { /* ignore */ } }
    },
    askDelete (item) { this.active = item; this.deleteOpen = true; },
    async doDelete () {
      try { await this.$api.dictDelete(this.name, this.active.id); this.notifyOk(_tr('Запис видалено')); this.$store.dispatch('dictionaries/invalidate', this.name); this.load(); } catch (e) { this.notifyError(e); }
    },
    actionLabel (a) { return { CREATE: _tr('Створити'), UPDATE: _tr('Оновити'), SKIP: _tr('Пропустити'), ERROR: _tr('Помилка') }[a] || a; },
    actionColor (a) { return { CREATE: 'positive', UPDATE: 'primary', SKIP: 'grey-6', ERROR: 'negative' }[a] || 'grey'; },
    openImport () { this.importFile = null; this.importPreview = null; this.importOpen = true; },
    async doExport (format) {
      try {
        const blob = await this.$api.dictExport(this.name, format);
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a'); a.href = url; a.download = `${this.name}.${format}`; document.body.appendChild(a); a.click(); document.body.removeChild(a);
        window.URL.revokeObjectURL(url);
      } catch (e) { this.notifyError(e); }
    },
    async runImport (dryRun) {
      this.importing = true;
      try {
        const text = await this.readFile(this.importFile);
        const res = await this.$api.dictImportText(this.name, text, dryRun);
        if (dryRun) this.importPreview = res;
        else {
          this.notifyOk(_tr('Імпорт виконано: створено {0}, оновлено {1}, пропущено {2}, з помилками {3}', [res.created, res.updated, res.skipped, res.errors]));
          this.importOpen = false; this.importPreview = null; this.$store.dispatch('dictionaries/invalidate', this.name); this.load();
        }
      } catch (e) { this.notifyError(e); } finally { this.importing = false; }
    },
    readFile (file) {
      return new Promise((resolve, reject) => {
        const r = new FileReader();
        r.onload = () => resolve(String(r.result || ''));
        r.onerror = () => reject(new Error(_tr('Не вдалося прочитати файл')));
        r.readAsText(file, 'utf-8');
      });
    }
  }
};
</script>
