<template>
  <div class="import-page" data-testid="importPage">
    <page-header :title="$tr('Імпорт результатів')" icon="fas fa-file-import" :subtitle="$tr('Пакетний імпорт від зовнішніх підрядників або автономних аналізаторів: CSV / XLSX / XML → попередній перегляд (dryRun) → застосування')" :breadcrumbs="[{ label: $tr('Імпорт результатів') }]" />

    <div class="row q-col-gutter-md">
      <div class="col-12 col-md-4">
        <div class="medlink-card q-pa-md">
          <q-file v-model="file" outlined dense :label="$tr('Файл CSV / XLSX / XML')" accept=".csv,.xlsx,.xml,.txt" data-testid="importFile" @input="preview = null">
            <template v-slot:prepend><q-icon name="attach_file" /></template>
          </q-file>
          <div class="text-caption text-grey-7 q-mt-sm" data-guide-id="import-hint">{{ $tr('Колонки: {0}', [importColumnsText]) }}</div>
          <div class="row q-gutter-sm q-mt-md">
            <q-btn outline color="primary" icon="preview" :label="$tr('Перевірити')" :disable="!can('ResultsImport') || !file" :loading="busy" data-testid="importDryRun" @click="run(true)" />
            <q-btn color="positive" icon="publish" :label="$tr('Застосувати')" :disable="!can('ResultsImport') || !file || !preview" :loading="busy" data-testid="importApply" @click="run(false)" />
          </div>
          <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
          <div v-if="applied" class="q-mt-md">
            <q-banner dense rounded class="bg-green-1 text-green-9"><q-icon name="check_circle" /> {{ $tr('Імпортовано: прийнято {0}, зіставлено {1}, не зіставлено {2}', [applied.accepted, applied.matched, (applied.unmatched || []).length]) }}</q-banner>
          </div>
        </div>
      </div>
      <div class="col-12 col-md-8">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ $tr('Попередній перегляд') }}</span><span v-if="preview" class="text-caption text-grey-6">{{ $tr('рядків: {0} · помилок: {1}', [rows.length, errorsCount]) }}</span></div>
          <q-table v-if="preview" :data="rows" :columns="columns" dense flat row-key="_i" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Рядків немає')" data-testid="importPreview">
            <template v-slot:body="props">
              <q-tr :props="props" :class="{ 'bg-red-1': rowError(props.row), 'row-status--rejected': !rowError(props.row) && !props.row.matched && props.row.matched !== undefined }">
                <q-td v-for="c in columns" :key="c.name" :props="props">
                  <template v-if="c.name === 'status'">
                    <q-badge v-if="rowError(props.row)" color="negative" :label="rowError(props.row)" />
                    <q-badge v-else-if="props.row.matched === false" color="warning" text-color="dark" :label="$tr('не зіставлено')" />
                    <q-badge v-else color="positive" :label="$tr('Зіставлено')" />
                  </template>
                  <template v-else>{{ props.row[c.field] }}</template>
                </q-td>
              </q-tr>
            </template>
          </q-table>
          <empty-state v-else :title="$tr('Завантажте файл і натисніть «Перевірити»')" icon="table_view" :hint="$tr('Сервер поверне розібрані рядки, зіставлення зі штрихкодами/тестами та помилки')" />
          <div v-if="preview && (preview.warnings || preview.errors) && (preview.warnings || preview.errors).length" class="q-pa-sm">
            <q-banner v-for="(w, i) in (preview.warnings || preview.errors)" :key="i" dense class="bg-orange-1 text-orange-10 q-mb-xs">{{ typeof w === 'string' ? w : (w.message || JSON.stringify(w)) }}</q-banner>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import canMixin from '../../mixins/canMixin';

const IMPORT_COLUMNS = {
  barcode: _tr('Штрихкод'), testCode: _tr('Код показника'), testName: _tr('Показник'), value: _tr('Значення'), unit: _tr('Одиниця'), measuredAt: _tr('Час вимірювання'),
  flags: _tr('Прапорці'), flag: _tr('Прапорець'), orderNumber: _tr('Замовлення'), patientName: _tr('Пацієнт'), analyzerCode: _tr('Прилад'), comment: _tr('Коментар'), line: _tr('Рядок'), rowNumber: _tr('Рядок')
};

export default {
  name: 'ImportResults',
  mixins: [apiMixin, canMixin],
  data () { return { file: null, preview: null, applied: null, busy: false, error: '' }; },
  computed: {
    rows () {
      const p = this.preview; if (!p) return [];
      const list = Array.isArray(p) ? p : (p.rows || p.items || p.results || p.parsedResults || []);
      return list.map((r, i) => ({ _i: i, ...r }));
    },
    columns () {
      const first = this.rows[0];
      const keys = first ? Object.keys(first).filter(k => !['_i', 'matched', 'error', 'errors', 'orderTestId'].includes(k)) : ['barcode', 'testCode', 'value', 'unit', 'measuredAt', 'flags'];
      return [...keys.map(k => ({ name: k, label: IMPORT_COLUMNS[k] || k, field: k, align: 'left' })), { name: 'status', label: _tr('Статус'), align: 'left' }];
    },
    errorsCount () { return this.rows.filter(r => this.rowError(r)).length; },
    importColumnsText () { return ['barcode', 'testCode', 'value', 'unit', 'measuredAt', 'flags'].map(k => IMPORT_COLUMNS[k]).join('; '); }
  },
  methods: {
    rowError (r) { if (r.error) return r.error; if (Array.isArray(r.errors) && r.errors.length) return r.errors.join('; '); return null; },
    async run (dryRun) {
      this.busy = true; this.error = '';
      const fd = new FormData(); fd.append('file', this.file);
      try {
        const res = await this.$api.importResults(fd, dryRun);
        if (dryRun) { this.preview = res; this.applied = null; } else { this.applied = res; this.notifyOk(_tr('Імпорт застосовано')); }
      } catch (e) { this.error = e.userMessage || _tr('Помилка імпорту'); } finally { this.busy = false; }
    }
  }
};
</script>
