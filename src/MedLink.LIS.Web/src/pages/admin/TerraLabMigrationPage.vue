<template>
  <div class="terralab-page" data-testid="terralabPage">
    <page-header :title="tr('Міграція з TerraLab')" icon="fas fa-file-import" :subtitle="tr('Перенесення довідників, показників, контрагентів, пацієнтів і історичних результатів. Спочатку — пробний прогін')" :breadcrumbs="[{ label: tr('Адміністрування') }, { label: tr('Міграція з TerraLab') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="tl-refresh" @click="loadReports" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadReports" />

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-5">
        <div class="medlink-card" data-guide-id="tl-form">
          <div class="medlink-card__title"><span>{{ tr('Файл вивантаження') }}</span></div>
          <div class="q-pa-sm q-gutter-sm">
            <q-file v-model="file" dense outlined :label="tr('Файл (JSON пакет terralab-export або текстове вивантаження довідника)')" accept=".json,.txt,.csv" data-guide-id="tl-file" @input="readFile" />
            <q-select v-model="kind" :options="kindOptions" emit-value map-options dense outlined :label="tr('Вид вмісту')" data-guide-id="tl-kind" :hint="tr('Для JSON-пакета — «Пакет JSON»; для текстового довідника оберіть його вид')" />
            <div class="row q-gutter-sm">
              <q-btn unelevated color="primary" icon="visibility" :label="tr('Пробний прогін')" :disable="!content" :loading="running === 'dry'" data-guide-id="tl-dry" data-testid="tlDry" @click="run(true)" />
              <q-btn unelevated color="negative" icon="play_arrow" :label="tr('Виконати міграцію')" :disable="!canApply" :loading="running === 'apply'" data-guide-id="tl-apply" data-testid="tlApply" @click="confirmApply" />
            </div>
            <div class="text-caption text-grey-7">{{ tr('Виконати можна лише після пробного прогону цього самого файла без помилок. Повторний запуск нічого не дублює.') }}</div>
          </div>
        </div>

        <div class="medlink-card q-mt-sm" data-guide-id="tl-catalog">
          <div class="medlink-card__title"><span>{{ tr('Що переноситься') }}</span></div>
          <q-list dense class="q-pa-sm">
            <q-item v-for="e in catalog.entities || []" :key="e.key"><q-item-section><q-item-label>{{ e.title }}</q-item-label><q-item-label caption>{{ e.source }} → {{ e.target }}</q-item-label></q-item-section></q-item>
          </q-list>
          <div class="q-pa-sm text-caption text-grey-7" v-for="(n, i) in catalog.notMigrated || []" :key="i">{{ tr('Не переноситься: {0}', [n]) }}</div>
        </div>
      </div>

      <div class="col-12 col-md-7">
        <div v-if="result" class="medlink-card" data-guide-id="tl-result">
          <div class="medlink-card__title"><span>{{ result.mode === 'DRY_RUN' ? tr('Пробний прогін') : tr('Міграцію виконано') }}</span>
            <q-badge :color="result.status === 'DONE' ? 'positive' : 'negative'" class="q-ml-sm" :label="result.status" />
          </div>
          <q-markup-table dense flat class="q-pa-sm">
            <thead><tr><th class="text-left">{{ tr('Сутність') }}</th><th>{{ tr('Всього') }}</th><th>{{ tr('Створено') }}</th><th>{{ tr('Прив’язано') }}</th><th>{{ tr('Пропущено') }}</th><th>{{ tr('Помилки') }}</th></tr></thead>
            <tbody>
              <tr v-for="(t, key) in result.totals" :key="key">
                <td class="text-left">{{ entityTitle(key) }}</td><td>{{ t.total }}</td><td>{{ t.created }}</td><td>{{ t.linked }}</td><td>{{ t.skipped }}</td><td :class="t.errors ? 'text-negative text-weight-bold' : ''">{{ t.errors }}</td>
              </tr>
            </tbody>
          </q-markup-table>
          <div v-if="result.reportTruncated" class="q-px-sm text-caption text-grey-7">{{ tr('Звіт скорочено: показано помилки та перші рядки.') }}</div>
          <q-table :data="result.report || []" :columns="reportColumns" row-key="__i" dense flat :pagination="{ rowsPerPage: 12 }" :no-data-label="tr('Рядків немає')" class="q-mt-sm" data-guide-id="tl-report">
            <template v-slot:body-cell-action="props">
              <q-td :props="props"><q-badge :color="actionColor(props.row.action)" :label="props.row.action" /></q-td>
            </template>
          </q-table>
        </div>

        <div class="medlink-card q-mt-sm" data-guide-id="tl-history">
          <div class="medlink-card__title"><span>{{ tr('Журнал запусків') }}</span></div>
          <q-table :data="reports" :columns="historyColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 8 }" :no-data-label="tr('Запусків ще не було')">
            <template v-slot:body="props">
              <q-tr :props="props" class="cursor-pointer" @click="openReport(props.row)">
                <q-td key="startedAt" :props="props">{{ formatDateTime(props.row.startedAt) }}</q-td>
                <q-td key="fileName" :props="props">{{ props.row.fileName || '—' }}</q-td>
                <q-td key="mode" :props="props"><q-badge :color="props.row.mode === 'APPLY' ? 'primary' : 'blue-grey'" :label="props.row.mode === 'APPLY' ? tr('Виконано') : tr('Пробний')" /></q-td>
                <q-td key="status" :props="props">{{ props.row.status }}</q-td>
              </q-tr>
            </template>
          </q-table>
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '../../utils/platformText';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime } from '../../utils/format';

const TITLES = { biomaterials: _tr('Біоматеріали'), tubes: _tr('Типи пробірок'), methods: _tr('Методики'), analyzerTypes: _tr('Типи аналізаторів'), services: _tr('Показники'), partners: _tr('Контрагенти'), patients: _tr('Пацієнти'), results: _tr('Історичні результати') };

export default {
  name: 'TerraLabMigrationPage',
  mixins: [apiMixin],
  data () {
    return {
      file: null, content: '', fileName: '', kind: null, running: null, result: null, dryOkFor: null, reports: [], catalog: {},
      kindOptions: [{ value: null, label: _tr('Пакет JSON (terralab-export)') }, { value: 'biomaterials', label: _tr('Текст: біоматеріали') }, { value: 'tubes', label: _tr('Текст: пробірки') }, { value: 'methods', label: _tr('Текст: методики') }, { value: 'analyzerTypes', label: _tr('Текст: типи аналізаторів') }],
      reportColumns: [
        { name: 'entity', label: _tr('Сутність'), field: r => TITLES[r.entity] || r.entity, align: 'left' }, { name: 'sourceKey', label: _tr('Ключ у TerraLab'), field: 'sourceKey', align: 'left' },
        { name: 'action', label: _tr('Дія'), field: 'action', align: 'left' }, { name: 'targetKey', label: _tr('У ЛІС'), field: 'targetKey', align: 'left' }, { name: 'reason', label: _tr('Причина'), field: 'reason', align: 'left' }
      ],
      historyColumns: [
        { name: 'startedAt', label: _tr('Початок'), align: 'left' }, { name: 'fileName', label: _tr('Файл'), align: 'left' }, { name: 'mode', label: _tr('Режим'), align: 'left' }, { name: 'status', label: _tr('Стан'), align: 'left' }
      ]
    };
  },
  computed: {
    canApply () { return !!this.content && this.dryOkFor === this.signature(); }
  },
  async created () {
    const [catalog] = await Promise.all([this.callApi(() => this.$api.terralabCatalog(), { loading: false }), this.loadReports()]);
    if (catalog) this.catalog = catalog;
  },
  methods: {
    tr: _tr,
    formatDateTime,
    entityTitle (key) { return TITLES[key] || key; },
    actionColor (a) { return { CREATE: 'positive', LINK: 'primary', SKIP: 'grey', ERROR: 'negative' }[a] || 'grey'; },
    signature () { return `${this.fileName}|${this.kind}|${this.content.length}`; },
    async loadReports () {
      const res = await this.callApi(() => this.$api.terralabReports(), { loading: false });
      if (res) this.reports = res.items || [];
    },
    readFile (f) {
      this.content = ''; this.fileName = f ? f.name : ''; this.dryOkFor = null; this.result = null;
      if (!f) return;
      const reader = new FileReader();
      reader.onload = () => { this.content = String(reader.result || ''); if (!this.kind && !this.content.trimStart().startsWith('{')) this.$q.notify({ type: 'info', message: _tr('Файл не схожий на JSON-пакет — оберіть вид текстового довідника') }); };
      reader.readAsText(f, 'utf-8');
    },
    async run (dryRun) {
      this.running = dryRun ? 'dry' : 'apply';
      try {
        const res = await this.callApi(() => this.$api.terralabRun({ fileName: this.fileName, content: this.content, kind: this.kind, dryRun }), { loading: false });
        if (res) {
          this.result = { ...res, report: (res.report || []).map((r, i) => ({ ...r, __i: i })) };
          const errors = Object.values(res.totals || {}).reduce((s, t) => s + t.errors, 0);
          this.dryOkFor = dryRun && errors === 0 ? this.signature() : null;
          if (!dryRun) this.dryOkFor = null;
          await this.loadReports();
        }
      } finally { this.running = null; }
    },
    confirmApply () {
      this.$q.dialog({ title: _tr('Виконати міграцію'), message: _tr('Дані буде записано в ЛІС. Повторний запуск того самого файла нічого не дублює. Продовжити?'), cancel: true, persistent: true }).onOk(() => this.run(false));
    },
    async openReport (row) {
      const res = await this.callApi(() => this.$api.terralabReport(row.id), { loading: false });
      if (res) this.result = { ...res, report: (res.report || []).map((r, i) => ({ ...r, __i: i })) };
    }
  }
};
</script>
