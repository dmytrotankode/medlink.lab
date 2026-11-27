<template>
  <div class="row q-col-gutter-sm">
    <div class="col-12 col-md-4">
      <div class="medlink-card">
        <div class="medlink-card__title"><span>{{ t('Шаблони етикеток') }}</span><q-btn dense unelevated color="primary" icon="add" :label="t('Новий')" data-guide-id="ld-add" data-testid="ldAdd" @click="open(null)" /></div>
        <q-list separator dense>
          <q-item v-for="t in items" :key="t.id" clickable :active="form.id === t.id" @click="open(t)">
            <q-item-section><q-item-label>{{ t.name }}</q-item-label><q-item-label caption>{{ t('{0}×{1} мм · {2}', [t.widthMm, t.heightMm, t.printerLanguage || 'PDF']) }}<span v-if="t.isDefault"> {{ t('· за замовчуванням') }}</span></q-item-label></q-item-section>
            <q-item-section side><q-btn flat dense icon="delete" color="negative" @click.stop="remove(t)" /></q-item-section>
          </q-item>
          <q-item v-if="!items.length"><q-item-section class="text-grey-6">{{ t('Шаблонів ще немає — діє стандартна етикетка') }}</q-item-section></q-item>
        </q-list>
      </div>
    </div>
    <div class="col-12 col-md-8">
      <div v-if="editing" class="medlink-card q-pa-sm" data-guide-id="ld-editor">
        <div class="row q-col-gutter-sm">
          <div class="col-12 col-md-5"><q-input v-model="form.name" dense outlined :label="t('Назва *')" data-testid="ldName" /></div>
          <div class="col-4 col-md-2"><q-input v-model.number="form.widthMm" type="number" dense outlined :label="t('Ширина, мм')" /></div>
          <div class="col-4 col-md-2"><q-input v-model.number="form.heightMm" type="number" dense outlined :label="t('Висота, мм')" /></div>
          <div class="col-4 col-md-3"><q-select v-model="form.printerLanguage" :options="[{ label: t('PDF (звичайний принтер)'), value: null }, { label: 'ZPL (Zebra)', value: 'ZPL' }, { label: 'EPL', value: 'EPL' }]" emit-value map-options dense outlined :label="t('Принтер')" /></div>
          <div class="col-12 col-md-6"><q-input v-model="form.printerName" dense outlined :label="t('Назва принтера (необов\'язково)')" /></div>
          <div class="col-12 col-md-6"><q-toggle v-model="form.isDefault" :label="t('Основна етикетка')" /></div>
        </div>
        <div class="text-caption text-grey-7 q-mt-sm">{{ t('Поля етикетки (координати від лівого верхнього кута, мм)') }}</div>
        <div v-for="(f, i) in form.fields" :key="i" class="row q-col-gutter-xs q-mb-xs items-center">
          <div class="col-4"><q-select v-model="f.field" :options="fieldOptions" emit-value map-options dense outlined :label="t('Поле')" /></div>
          <div class="col-2"><q-input v-model.number="f.x" type="number" dense outlined label="X" /></div>
          <div class="col-2"><q-input v-model.number="f.y" type="number" dense outlined label="Y" /></div>
          <div class="col-2"><q-input v-model.number="f.fontSize" type="number" dense outlined :label="t('Шрифт')" /></div>
          <div class="col-1"><q-checkbox v-model="f.bold" dense :label="t('Ж')" /></div>
          <div class="col-1"><q-btn flat dense icon="close" @click="form.fields.splice(i, 1)" /></div>
          <div v-if="f.field === 'text'" class="col-12"><q-input v-model="f.text" dense outlined :label="t('Напис')" /></div>
        </div>
        <q-btn flat dense color="primary" icon="add" :label="t('Додати поле')" @click="form.fields.push({ field: 'barcode', x: 2, y: 2, fontSize: 7, bold: false })" />
        <div class="row q-mt-sm q-gutter-xs">
          <q-btn unelevated color="primary" :label="t('Зберегти')" data-testid="ldSave" @click="save" />
          <q-btn outline color="primary" icon="visibility" :label="t('Перегляд PDF')" data-guide-id="ld-preview" @click="preview" />
          <q-btn v-if="form.printerLanguage" outline color="primary" icon="code" :label="t('Код для принтера')" @click="code" />
        </div>
        <pre v-if="printerCode" class="q-mt-sm bg-grey-2 q-pa-sm" style="white-space: pre-wrap">{{ printerCode }}</pre>
      </div>
      <div v-else class="text-grey-6 q-pa-md">{{ t('Виберіть шаблон або створіть новий.') }}</div>
    </div>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'LabelDesignerPanel',
  mixins: [apiMixin],
  data () { return { items: [], catalog: null, form: this.blank(), editing: false, printerCode: '' }; },
  computed: {
    fieldOptions () { const f = (this.catalog && this.catalog.fields) || []; return f.map(x => ({ label: x.label || x.key, value: x.key || x.field })); }
  },
  created () { this.load(); },
  methods: {
    t,
    blank () { return { id: null, name: '', widthMm: 40, heightMm: 25, dpi: 203, printerLanguage: null, printerName: '', isDefault: false, fields: [{ field: 'patientName', x: 2, y: 2, fontSize: 7, bold: true }, { field: 'barcodeImage', x: 2, y: 8, fontSize: 7, bold: false, barcodeType: 'CODE128', barcodeHeight: 10 }] }; },
    async load () {
      this.catalog = await this.callApi(() => this.$api.labelFields());
      this.items = (await this.callApi(() => this.$api.labelTemplates(), { loading: false })) || [];
    },
    open (t) { this.form = t ? JSON.parse(JSON.stringify(t)) : this.blank(); this.editing = true; this.printerCode = ''; },
    async save () {
      const r = await this.callApi(() => this.$api.saveLabelTemplate(this.form.id, this.form), { success: t('Шаблон збережено') });
      if (r) { this.form.id = r.id; this.load(); }
    },
    remove (t) { this.$q.dialog({ title: t('Видалити шаблон «{0}»?', [t.name]), cancel: true }).onOk(async () => { await this.callApi(() => this.$api.deleteLabelTemplate(t.id)); if (this.form.id === t.id) this.editing = false; this.load(); }); },
    async preview () {
      const blob = await this.callApi(() => this.$api.labelPreviewPdf(this.form));
      if (blob) window.open(window.URL.createObjectURL(blob), '_blank');
    },
    async code () { this.printerCode = (await this.callApi(() => this.$api.labelPreviewCode(this.form))) || ''; }
  }
};
</script>
