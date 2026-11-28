<template>
  <q-btn flat dense round size="sm" icon="download" color="grey-8" :loading="exporting" :aria-label="$tr('Експорт таблиці')" data-guide-id="table-export" data-testid="tableExport" @click.stop>
    <q-tooltip>{{ $tr('Експорт таблиці в Excel або CSV: видимі колонки, фільтр і сортування як на екрані') }}</q-tooltip>
    <q-menu auto-close>
      <q-list dense style="min-width: 200px">
        <q-item clickable data-testid="tableExportXlsx" @click="doExport('xlsx')">
          <q-item-section avatar><q-icon name="table_view" color="green-8" /></q-item-section>
          <q-item-section>Excel (XLSX)</q-item-section>
        </q-item>
        <q-item clickable data-testid="tableExportCsv" @click="doExport('csv')">
          <q-item-section avatar><q-icon name="description" color="grey-8" /></q-item-section>
          <q-item-section>{{ $tr('CSV (для Excel, «;»)') }}</q-item-section>
        </q-item>
      </q-list>
    </q-menu>
  </q-btn>
</template>

<script>
import { tr as _tr } from '@/i18n';
import labApi from '../../services/labApiService';
import { buildExportPayload, toCsv, safeFileName } from '../../utils/tableExport';

/**
 * Кнопка «Експорт таблиці» (FR-TND-007): <table-export-button :columns="columns" :rows="filteredRows" title="Назва" />.
 * columns — опис колонок q-table, rows — рядки, як їх бачить користувач (після фільтра й сортування).
 */
export default {
  name: 'TableExportButton',
  props: {
    columns: { type: Array, required: true },
    rows: { type: Array, required: true },
    title: { type: String, default: 'Таблиця' }
  },
  data () { return { exporting: false }; },
  methods: {
    save (blob, name) {
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url; a.download = name;
      document.body.appendChild(a); a.click(); document.body.removeChild(a);
      setTimeout(() => URL.revokeObjectURL(url), 2000);
    },
    async doExport (format) {
      const payload = buildExportPayload({ title: this.title, format, columns: this.columns, rows: this.rows });
      if (!payload.columns.length) { this.$q.notify({ type: 'warning', message: _tr('У таблиці немає колонок для експорту') }); return; }
      if (!payload.rows.length) this.$q.notify({ type: 'info', message: _tr('Таблиця порожня — експортується лише рядок заголовків') });
      this.exporting = true;
      try {
        this.save(await labApi.exportTable(payload), safeFileName(payload.title, format));
      } catch (e) {
        if (format === 'csv') {
          // сервер недоступний — CSV формується в браузері
          this.save(new Blob([toCsv(payload)], { type: 'text/csv;charset=utf-8' }), safeFileName(payload.title, 'csv'));
        } else {
          this.$q.notify({ type: 'negative', message: (_tr('Не вдалося сформувати XLSX:') + ' ') + ((e && e.userMessage) || _tr('немає зв\'язку із сервером')) + _tr('. Спробуйте CSV.') });
        }
      } finally { this.exporting = false; }
    }
  }
};
</script>
