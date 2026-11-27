<template>
  <div>
    <div class="medlink-card q-mb-sm">
      <div class="medlink-card__title">
        <span>{{ t('Власні звіти') }}</span>
        <q-btn v-if="canDesign" dense unelevated color="primary" icon="add" :label="t('Новий звіт')" data-guide-id="rd-add" data-testid="rdAdd" @click="open(null)" />
      </div>
      <q-markup-table flat dense>
        <thead><tr><th class="text-left">{{ t('Назва') }}</th><th class="text-left">{{ t('Набір даних') }}</th><th class="text-left">{{ t('Ролі') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="r in items" :key="r.id">
            <td>{{ r.name }}</td><td>{{ r.datasetTitle }}</td><td>{{ r.roles || t('автор та адміністратор') }}</td>
            <td class="text-right">
              <q-btn flat dense icon="play_arrow" color="primary" :label="t('Сформувати')" @click="run(r)" />
              <template v-if="canDesign"><q-btn flat dense icon="edit" @click="open(r)" /><q-btn flat dense icon="delete" color="negative" @click="remove(r)" /></template>
            </td>
          </tr>
          <tr v-if="!items.length"><td colspan="4" class="text-grey-6">{{ t('Власних звітів ще немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>

    <div v-if="result" class="medlink-card" data-guide-id="rd-result">
      <div class="medlink-card__title">
        <span>{{ t('{0} · рядків: {1}', [result.title || t('Результат'), result.rows.length]) }}</span>
        <span>
          <q-btn v-for="f in formats" :key="f" flat dense color="primary" :label="f.toUpperCase()" @click="exportAs(f)" />
        </span>
      </div>
      <q-markup-table flat dense>
        <thead><tr><th v-for="c in result.columns" :key="c.key" class="text-left">{{ c.title || c.label || c.key }}</th></tr></thead>
        <tbody><tr v-for="(row, i) in result.rows.slice(0, 200)" :key="i"><td v-for="c in result.columns" :key="c.key">{{ row[c.key] }}</td></tr></tbody>
      </q-markup-table>
    </div>

    <q-dialog v-model="dlg" persistent>
      <q-card style="min-width: 760px; max-width: 95vw" data-guide-id="rd-dialog">
        <q-card-section class="text-h6">{{ form.id ? t('Редагування звіту') : t('Новий звіт') }}</q-card-section>
        <q-card-section class="row q-col-gutter-sm">
          <div class="col-12 col-md-6"><q-input v-model="form.name" dense outlined :label="t('Назва *')" data-testid="rdName" /></div>
          <div class="col-12 col-md-6"><q-select v-model="form.dataset" :options="datasetOptions" emit-value map-options dense outlined :label="t('Набір даних')" data-guide-id="rd-dataset" @input="onDataset" /></div>
          <div class="col-12"><q-select v-model="form.definition.columns" :options="fieldOptions" emit-value map-options multiple use-chips dense outlined :label="t('Колонки')" data-guide-id="rd-columns" /></div>
          <div class="col-12 col-md-6"><q-select v-model="form.definition.groupBy" :options="fieldOptions" emit-value map-options multiple use-chips dense outlined :label="t('Групувати за')" data-guide-id="rd-group" /></div>
          <div class="col-12 col-md-6"><q-select v-model="form.roles" :options="roleOptions" emit-value map-options multiple use-chips dense outlined :label="t('Хто бачить у меню звітів')" data-guide-id="rd-roles" /></div>
          <div class="col-12">
            <div class="text-caption text-grey-7">{{ t('Підсумки (для згрупованих звітів)') }}</div>
            <div v-for="(a, i) in form.definition.aggregates" :key="'a' + i" class="row q-col-gutter-xs q-mb-xs">
              <div class="col-4"><q-select v-model="a.field" :options="numericOptions" emit-value map-options dense outlined :label="t('Поле')" /></div>
              <div class="col-3"><q-select v-model="a.fn" :options="fns" dense outlined :label="t('Функція')" /></div>
              <div class="col-4"><q-input v-model="a.as" dense outlined :label="t('Назва колонки')" /></div>
              <div class="col-1"><q-btn flat dense icon="close" @click="form.definition.aggregates.splice(i, 1)" /></div>
            </div>
            <q-btn flat dense color="primary" icon="add" :label="t('Підсумок')" @click="form.definition.aggregates.push({ field: null, fn: 'count', as: '' })" />
          </div>
          <div class="col-12">
            <div class="text-caption text-grey-7">{{ t('Фільтри') }}</div>
            <div v-for="(f, i) in form.definition.filters" :key="'f' + i" class="row q-col-gutter-xs q-mb-xs">
              <div class="col-4"><q-select v-model="f.field" :options="fieldOptions" emit-value map-options dense outlined :label="t('Поле')" /></div>
              <div class="col-3"><q-select v-model="f.op" :options="ops" dense outlined :label="t('Умова')" /></div>
              <div class="col-4"><q-input v-model="f.value" dense outlined :label="t('Значення')" /></div>
              <div class="col-1"><q-btn flat dense icon="close" @click="form.definition.filters.splice(i, 1)" /></div>
            </div>
            <q-btn flat dense color="primary" icon="add" :label="t('Фільтр')" @click="form.definition.filters.push({ field: null, op: 'eq', value: '' })" />
          </div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="t('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="t('Зберегти')" data-testid="rdSave" @click="save" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { downloadBlob } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'ReportDesignerPanel',
  mixins: [apiMixin],
  data () {
    return {
      items: [], datasets: [], dlg: false, form: this.blank(), result: null, current: null,
      formats: ['xlsx', 'xls', 'pdf', 'csv', 'docx', 'doc', 'rtf', 'odt', 'ods', 'dbf'],
      fns: ['count', 'sum', 'avg', 'median', 'min', 'max'], ops: ['eq', 'neq', 'contains', 'gt', 'gte', 'lt', 'lte', 'in'],
      roleOptions: [{ label: t('Лікар-лаборант'), value: 'LAB_DOCTOR' }, { label: t('Лаборант'), value: 'LAB_TECHNICIAN' }, { label: t('Реєстратор'), value: 'REGISTRAR' }, { label: t('Адміністратор'), value: 'LAB_ADMIN' }]
    };
  },
  computed: {
    canDesign () { return allows(this.$store.state.context.rights, 'ReportDesigner'); },
    datasetOptions () { return this.datasets.map(d => ({ label: d.title, value: d.dataset })); },
    fields () { const d = this.datasets.find(x => x.dataset === this.form.dataset); return d ? d.fields : []; },
    fieldOptions () { return this.fields.map(f => ({ label: f.label, value: f.key })); },
    numericOptions () { return this.fields.filter(f => f.numeric).map(f => ({ label: f.label, value: f.key })); }
  },
  created () { this.load(); },
  methods: {
    t,
    blank () { return { id: null, name: '', dataset: 'orders', roles: [], definition: { columns: [], groupBy: [], aggregates: [], filters: [], sort: [] } }; },
    async load () {
      this.datasets = (await this.callApi(() => this.$api.designerDatasets())) || [];
      this.items = (await this.callApi(() => this.$api.designerReports(), { loading: false })) || [];
    },
    onDataset () { this.form.definition = { columns: [], groupBy: [], aggregates: [], filters: [], sort: [] }; },
    open (r) {
      this.form = r ? { id: r.id, name: r.name, dataset: r.dataset, roles: r.roles ? r.roles.split(',') : [], definition: JSON.parse(JSON.stringify(r.definition)) } : this.blank();
      this.dlg = true;
    },
    async save () {
      const body = { name: this.form.name, dataset: this.form.dataset, roles: this.form.roles.join(','), definition: this.form.definition };
      const r = await this.callApi(() => this.$api.designerSave(this.form.id, body), { success: t('Звіт збережено') });
      if (r) { this.dlg = false; this.load(); }
    },
    remove (r) { this.$q.dialog({ title: t('Видалити звіт «{0}»?', [r.name]), cancel: true }).onOk(async () => { await this.callApi(() => this.$api.designerDelete(r.id)); this.load(); }); },
    async run (r) { this.current = r; this.result = await this.callApi(() => this.$api.designerRun(r.id, {})); },
    async exportAs (f) { downloadBlob(await this.$api.designerRun(this.current.id, {}, f), `report.${f === 'dbf' ? 'dbf' : f}`); }
  }
};
</script>
