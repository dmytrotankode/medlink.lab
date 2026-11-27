<!--
  Вбудований редактор документів DOCX / RTF / XLSX (FR-TND-009): працює у браузері без інтернету й зовнішніх сервісів,
  версії, відновлення, захист від одночасного редагування, права на редагування (лише користувачі з правом «Редактор документів»).
-->
<template>
  <div data-testid="documentsPage">
    <page-header :title="t('Документи лабораторії')" icon="fas fa-file-word" :subtitle="t('Шаблони, СОП, акти: редагування DOCX, RTF, XLSX прямо в браузері')" :breadcrumbs="[{ label: t('Документи') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="t('Оновити')" :loading="loading" @click="load" />
      <q-btn v-if="mayEdit" unelevated dense color="primary" icon="add" :label="t('Створити')" data-guide-id="doc-create" data-testid="docCreate" @click="createOpen = true" />
    </page-header>

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-4">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ t('Документи') }}</span><q-select v-model="category" :options="categories" emit-value map-options clearable dense outlined :label="t('Розділ')" style="min-width: 150px" @input="load" /></div>
          <q-list separator dense data-guide-id="doc-list">
            <q-item v-for="d in items" :key="d.id" data-guide-id="doc-item" clickable :active="current && current.id === d.id" @click="openDoc(d)">
              <q-item-section avatar><q-icon :name="d.kind === 'XLSX' ? 'grid_on' : 'description'" color="primary" /></q-item-section>
              <q-item-section><q-item-label>{{ d.name }}</q-item-label><q-item-label caption>{{ t('{0} · версія {1}', [d.kind, d.currentVersion]) }}</q-item-label></q-item-section>
            </q-item>
            <q-item v-if="!items.length"><q-item-section class="text-grey-6">{{ t('Документів ще немає') }}</q-item-section></q-item>
          </q-list>
        </div>
      </div>
      <div class="col-12 col-md-8">
        <div v-if="current" class="medlink-card q-pa-sm" data-guide-id="doc-editor">
          <div class="row items-center q-mb-sm">
            <div class="text-h6">{{ current.name }}</div><q-chip dense square class="q-ml-sm">{{ t('версія {0}', [version]) }}</q-chip>
            <q-space />
            <q-btn flat dense icon="history" :label="t('Версії')" data-guide-id="doc-versions" @click="showVersions" />
            <q-btn-dropdown flat dense icon="download" :label="t('Завантажити')" data-guide-id="doc-download-menu" data-testid="docDownload">
              <q-list dense>
                <q-item v-for="f in downloadFormats" :key="f.value" v-close-popup clickable :data-testid="'docDownload-' + f.value" @click="download(f.value)"><q-item-section>{{ f.label }}</q-item-section></q-item>
              </q-list>
            </q-btn-dropdown>
            <q-btn v-if="canEdit" flat dense icon="delete" color="negative" @click="remove" />
          </div>
          <q-banner v-if="!canEdit" dense rounded class="bg-blue-1 q-mb-sm">{{ t('Режим перегляду: немає права редагування документів.') }}</q-banner>
          <q-editor v-if="body.html !== undefined" v-model="body.html" :readonly="!canEdit" min-height="22rem" :toolbar="toolbar" data-guide-id="doc-qeditor" data-testid="docEditor" />
          <div v-else-if="body.sheets" data-guide-id="doc-grid">
            <q-tabs v-model="sheetIdx" dense align="left"><q-tab v-for="(s, i) in body.sheets" :key="i" :name="i" :label="s.name" /></q-tabs>
            <div style="overflow: auto; max-height: 28rem">
              <table class="doc-grid"><tbody>
                <tr v-for="(row, r) in sheet.rows" :key="r"><td v-for="(cell, c) in row" :key="c"><input :value="cell" :readonly="!canEdit" @input="setCell(r, c, $event.target.value)"></td></tr>
              </tbody></table>
            </div>
            <q-btn v-if="canEdit" flat dense icon="add" :label="t('Рядок')" @click="addRow" /><q-btn v-if="canEdit" flat dense icon="add" :label="t('Стовпець')" @click="addCol" />
          </div>
          <div class="row q-mt-sm q-gutter-sm items-center">
            <q-input v-model="comment" dense outlined :label="t('Коментар до версії')" style="min-width: 280px" />
            <q-btn v-if="canEdit" unelevated color="primary" icon="save" :label="t('Зберегти')" :loading="saving" data-guide-id="doc-save" data-testid="docSave" @click="save" />
          </div>
        </div>
        <div v-else class="text-grey-6 q-pa-md">{{ t('Виберіть документ або створіть новий.') }}</div>
      </div>
    </div>

    <q-dialog v-model="createOpen">
      <q-card style="min-width: 440px" data-guide-id="doc-create-dialog">
        <q-card-section class="text-h6">{{ t('Новий документ') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="form.name" dense outlined :label="t('Назва *')" data-testid="docName" />
          <q-select v-model="form.kind" :options="['DOCX', 'RTF', 'XLSX']" dense outlined :label="t('Тип')" />
          <q-select v-model="form.category" :options="categories" emit-value map-options dense outlined :label="t('Розділ')" />
          <q-file v-model="form.file" dense outlined accept=".docx,.doc,.rtf,.xlsx,.xls" :label="t('Або завантажити готовий файл (DOCX, DOC, RTF, XLSX, XLS)')" data-guide-id="doc-upload" />
          <div class="text-caption text-grey-7">{{ t('Старі .doc та .xls імпортуються: текст, таблиці й значення клітинок (форматування, зображення й формули не переносяться); у системі вони зберігаються як DOCX / XLSX.') }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="t('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="t('Створити')" :disable="!form.name" data-testid="docCreateOk" @click="create" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="versionsOpen">
      <q-card style="min-width: 520px">
        <q-card-section class="text-h6">{{ t('Версії документа') }}</q-card-section>
        <q-list separator dense>
          <q-item v-for="v in versions" :key="v.versionNo || v.version">
            <q-item-section><q-item-label>{{ t('Версія {0} · {1}', [v.versionNo || v.version, dt(v.savedAt || v.createdOn)]) }}</q-item-label><q-item-label caption>{{ v.savedByName || v.savedById }} · {{ v.comment }}</q-item-label></q-item-section>
            <q-item-section side><q-btn v-if="canEdit" flat dense color="primary" :label="t('Відновити')" @click="restore(v.versionNo || v.version)" /></q-item-section>
          </q-item>
        </q-list>
        <q-card-actions align="right"><q-btn flat :label="t('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { downloadBlob, formatDateTime } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'DocumentsPage',
  mixins: [apiMixin],
  data () {
    return {
      items: [], category: null, current: null, body: {}, version: 1, canEdit: true, comment: '', saving: false, sheetIdx: 0,
      createOpen: false, form: { name: '', kind: 'DOCX', category: 'OTHER', file: null }, versionsOpen: false, versions: [],
      categories: [{ label: t('Шаблони'), value: 'TEMPLATE' }, { label: t('СОП'), value: 'SOP' }, { label: t('Акти'), value: 'ACT' }, { label: t('Інше'), value: 'OTHER' }],
      toolbar: [['bold', 'italic', 'underline'], ['unordered', 'ordered'], ['left', 'center', 'right'], [{ label: t('Заголовок'), icon: 'title', list: 'no-icons', options: ['h1', 'h2', 'h3', 'p'] }], ['undo', 'redo']]
    };
  },
  computed: {
    mayEdit () { return allows(this.$store.state.context.rights, 'DocumentsEdit'); },
    sheet () { return (this.body.sheets && this.body.sheets[this.sheetIdx]) || { rows: [] }; },
    // FR-TND-041: збереження як .doc / .xls поряд із DOCX / RTF / XLSX
    downloadFormats () {
      const k = this.current && this.current.kind;
      if (k === 'XLSX') return [{ value: 'xlsx', label: 'XLSX (Excel)' }, { value: 'xls', label: 'XLS (Excel 97–2003)' }];
      if (k === 'RTF') return [{ value: 'rtf', label: 'RTF' }, { value: 'doc', label: t('DOC (Word 97–2003, вміст RTF)') }, { value: 'docx', label: 'DOCX (Word)' }];
      return [{ value: 'docx', label: 'DOCX (Word)' }, { value: 'doc', label: t('DOC (Word 97–2003, вміст RTF)') }, { value: 'rtf', label: 'RTF' }];
    }
  },
  created () { this.load(); },
  methods: {
    t,
    dt: formatDateTime,
    async load () { this.items = (await this.callApi(() => this.$api.documents(this.category))) || []; },
    async openDoc (d) {
      const e = await this.callApi(() => this.$api.documentEditor(d.id));
      if (!e) return;
      this.current = d; this.body = e.body || {}; this.version = e.version; this.canEdit = e.canEdit !== false; this.sheetIdx = 0; this.comment = '';
    },
    setCell (r, c, v) { this.$set(this.sheet.rows[r], c, v); },
    addRow () { this.sheet.rows.push((this.sheet.rows[0] || ['']).map(() => '')); },
    addCol () { this.sheet.rows.forEach(r => r.push('')); },
    async save () {
      this.saving = true;
      try {
        const body = this.body.html !== undefined ? { html: this.body.html } : { sheets: this.body.sheets };
        const r = await this.$api.documentSave(this.current.id, { ...body, baseVersion: this.version, comment: this.comment });
        this.version = r.currentVersion; this.comment = '';
        this.$q.notify({ type: 'positive', message: t('Збережено як версію {0}', [r.currentVersion]) });
        this.load();
      } catch (e) {
        const conflict = e && e.response && e.response.status === 409;
        this.$q.notify({ type: 'negative', message: conflict ? t('Документ уже змінив інший користувач. Оновіть його й повторіть правку.') : t('Не вдалося зберегти документ') });
      } finally { this.saving = false; }
    },
    async create () {
      const f = new FormData();
      f.append('name', this.form.name); f.append('kind', this.form.kind); f.append('category', this.form.category || 'OTHER');
      if (this.form.file) f.append('file', this.form.file);
      const d = await this.callApi(() => this.$api.documentCreate(f), { success: t('Документ створено') });
      if (d) { this.createOpen = false; this.form = { name: '', kind: 'DOCX', category: 'OTHER', file: null }; await this.load(); this.openDoc(d); }
    },
    async showVersions () { const v = await this.callApi(() => this.$api.documentVersions(this.current.id)); this.versions = (v && v.versions) || []; this.versionsOpen = true; },
    async restore (n) { await this.callApi(() => this.$api.documentRestore(this.current.id, n), { success: t('Версію відновлено як нову') }); this.versionsOpen = false; this.openDoc(this.current); this.load(); },
    async download (format) { const ext = format || this.current.kind.toLowerCase(); downloadBlob(await this.$api.documentFile(this.current.id, undefined, format), `${this.current.name}.${ext}`); },
    remove () { this.$q.dialog({ title: t('Видалити «{0}»?', [this.current.name]), cancel: true }).onOk(async () => { await this.callApi(() => this.$api.documentDelete(this.current.id)); this.current = null; this.load(); }); }
  }
};
</script>

<style scoped>
.doc-grid { border-collapse: collapse; }
.doc-grid td { border: 1px solid #ccc; padding: 0; }
.doc-grid input { border: 0; padding: 4px 6px; min-width: 90px; font: inherit; }
</style>
