<template>
  <div class="db-page" data-testid="dbMaintenancePage">
    <page-header :title="tr('Обслуговування БД')" icon="fas fa-database" :subtitle="tr('Резервні копії, перевірка відновлення, цілісність, розміри таблиць, архівування журналу аудиту')" :breadcrumbs="[{ label: tr('Адміністрування') }, { label: tr('Обслуговування БД') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="db-refresh" @click="loadAll" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadAll" />

    <!-- Огляд -->
    <div class="row q-col-gutter-sm q-mb-sm" data-guide-id="db-overview">
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Остання копія') }}</div><div class="text-subtitle1">{{ overview.lastBackupAt ? formatDateTime(overview.lastBackupAt) : tr('ще не створювали') }}</div><q-badge v-if="overview.lastBackupStatus" :color="overview.lastBackupStatus === 'OK' ? 'positive' : 'negative'" :label="overview.lastBackupStatus" /></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Розклад копій') }}</div><div class="text-subtitle1">{{ overview.scheduleHours ? tr('кожні {0} год', [overview.scheduleHours]) : tr('вимкнено') }}</div><div class="text-caption">{{ tr('зберігається {0} копій за розкладом', [overview.retention]) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Розмір бази') }}</div><div class="text-subtitle1">{{ sizes ? formatBytes(sizes.databaseBytes) : '—' }}</div><div class="text-caption">{{ tr('схема lab: {0}', [sizes ? formatBytes(sizes.schemaBytes) : '—']) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Журнал аудиту / архів') }}</div><div class="text-subtitle1">{{ overview.auditRows }} / {{ overview.auditArchiveRows }}</div></div></div>
    </div>

    <!-- Резервні копії -->
    <div class="medlink-card q-mb-sm">
      <div class="medlink-card__title row items-center">
        <span>{{ tr('Резервні копії') }}</span>
        <q-space />
        <q-input v-model="note" dense outlined :placeholder="tr('Примітка (необов’язково)')" style="width: 240px" class="q-mr-sm" data-guide-id="db-backup-note" />
        <q-btn unelevated dense color="primary" icon="backup" :label="tr('Створити копію')" :loading="busy === 'backup'" data-guide-id="db-backup-create" data-testid="dbBackupCreate" @click="createBackup" />
      </div>
      <q-table :data="backups" :columns="backupColumns" row-key="id" dense flat :pagination.sync="backupPagination" :no-data-label="tr('Копій ще немає')" data-guide-id="db-backups-table" data-testid="dbBackupsTable">
        <template v-slot:body="props">
          <q-tr :props="props">
            <q-td key="createdAt" :props="props">{{ formatDateTime(props.row.createdAt) }}</q-td>
            <q-td key="kind" :props="props">{{ kindLabel(props.row.kind) }}</q-td>
            <q-td key="size" :props="props">{{ props.row.status === 'OK' ? formatBytes(props.row.sizeBytes) : '—' }}</q-td>
            <q-td key="tables" :props="props">{{ props.row.status === 'OK' ? tr('{0} табл. · {1} рядків', [props.row.tableCount, props.row.rowCount]) : '—' }}</q-td>
            <q-td key="status" :props="props">
              <q-badge :color="props.row.status === 'OK' ? 'positive' : 'negative'" :label="props.row.status === 'OK' ? tr('Створено') : tr('Помилка')"><q-tooltip v-if="props.row.error">{{ props.row.error }}</q-tooltip></q-badge>
            </q-td>
            <q-td key="verify" :props="props">
              <q-badge v-if="props.row.verifyStatus" :color="props.row.verifyStatus === 'OK' ? 'positive' : 'negative'" :label="props.row.verifyStatus === 'OK' ? tr('Відновлення перевірено') : tr('Не відновлюється')"><q-tooltip>{{ props.row.verifyMessage }} · {{ formatDateTime(props.row.verifiedAt) }}</q-tooltip></q-badge>
              <span v-else class="text-grey-6">{{ tr('не перевіряли') }}</span>
            </q-td>
            <q-td key="note" :props="props">{{ props.row.note || '' }}</q-td>
            <q-td key="actions" :props="props" class="text-right">
              <q-btn v-if="props.row.status === 'OK'" flat dense size="sm" color="primary" icon="fact_check" :label="tr('Перевірити відновлення')" :loading="busy === 'verify-' + props.row.id" data-guide-id="db-backup-verify" @click="verify(props.row)" />
              <q-btn v-if="props.row.status === 'OK'" flat dense size="sm" color="primary" icon="download" data-guide-id="db-backup-download" @click="download(props.row)"><q-tooltip>{{ tr('Завантажити архів') }}</q-tooltip></q-btn>
              <q-btn flat dense size="sm" color="negative" icon="delete" data-guide-id="db-backup-delete" @click="remove(props.row)"><q-tooltip>{{ tr('Видалити копію') }}</q-tooltip></q-btn>
            </q-td>
          </q-tr>
        </template>
      </q-table>
      <div class="text-caption text-grey-7 q-pa-sm">
        {{ tr('Копія — архів із даними вашої організації (CSV по кожній таблиці). Перевірка відновлення завантажує дані в тимчасові таблиці й порівнює кількість рядків; бойова база не змінюється. Повна копія кластера PostgreSQL виконується службою сервера (tools/deploy/pg-backup.sh).') }}
      </div>
    </div>

    <div class="row q-col-gutter-sm">
      <!-- Цілісність -->
      <div class="col-12 col-md-6">
        <div class="medlink-card full-height">
          <div class="medlink-card__title row items-center"><span>{{ tr('Перевірка цілісності') }}</span><q-space /><q-btn unelevated dense color="primary" icon="rule" :label="tr('Перевірити')" :loading="busy === 'integrity'" data-guide-id="db-integrity-run" @click="runIntegrity" /></div>
          <div class="q-pa-sm" data-guide-id="db-integrity-result">
            <div v-if="!integrity" class="text-grey-6">{{ tr('Перевірка шукає недійсні індекси, неперевірені обмеження й рядки без батьківського запису.') }}</div>
            <template v-else>
              <q-banner dense :class="integrity.ok ? 'bg-green-1 text-green-9' : 'bg-red-1 text-red-9'">
                {{ tr('{0} · перевірено зовнішніх ключів: {1} · {2}', [integrity.ok ? tr('Помилок цілісності не знайдено') : tr('Знайдено проблеми цілісності'), integrity.checkedForeignKeys, formatDateTime(integrity.checkedAt)]) }}
              </q-banner>
              <q-list v-if="integrity.issues.length" dense separator class="q-mt-sm">
                <q-item v-for="(i, k) in integrity.issues" :key="k"><q-item-section avatar><q-icon :name="i.severity === 'error' ? 'error' : 'warning'" :color="i.severity === 'error' ? 'negative' : 'warning'" /></q-item-section><q-item-section>{{ i.message }}</q-item-section></q-item>
              </q-list>
            </template>
          </div>
        </div>
      </div>
      <!-- VACUUM / архівування -->
      <div class="col-12 col-md-6">
        <div class="medlink-card full-height">
          <div class="medlink-card__title"><span>{{ tr('Обслуговування таблиць і архів') }}</span></div>
          <div class="q-pa-sm">
            <div class="row q-col-gutter-sm items-center q-mb-md">
              <div class="col-6"><q-select v-model="vacuumMode" :options="vacuumOptions" emit-value map-options dense outlined :label="tr('Режим')" data-guide-id="db-vacuum-mode" /></div>
              <div class="col-6"><q-btn unelevated dense color="primary" icon="cleaning_services" :label="tr('Виконати')" :disable="!overview.vacuumAvailable" :loading="busy === 'vacuum'" data-guide-id="db-vacuum-run" @click="runVacuum" /></div>
              <div v-if="!overview.vacuumAvailable" class="col-12 text-caption text-negative">{{ tr('Не налаштовано з’єднання власника схеми (ConnectionStrings:MigratorConnection).') }}</div>
              <div v-if="vacuumResult" class="col-12 text-caption text-positive">{{ tr('Оброблено таблиць: {0} за {1} с ({2})', [vacuumResult.tables, vacuumResult.seconds, vacuumResult.mode]) }}</div>
            </div>
            <div class="row q-col-gutter-sm items-center">
              <div class="col-6"><q-input v-model.number="archiveYears" type="number" min="1" max="50" dense outlined :label="tr('Архівувати аудит старший за (років)')" data-guide-id="db-archive-years" /></div>
              <div class="col-6"><q-btn unelevated dense color="primary" icon="inventory_2" :label="tr('Архівувати')" :loading="busy === 'archive'" data-guide-id="db-archive-run" @click="runArchive" /></div>
              <div v-if="archiveResult" class="col-12 text-caption text-positive">{{ tr('Перенесено в архів: {0} записів; у архіві всього {1}', [archiveResult.moved, archiveResult.archiveTotal]) }}</div>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- Розміри таблиць -->
    <div class="medlink-card q-mt-sm">
      <div class="medlink-card__title"><span>{{ tr('Розмір таблиць') }}</span></div>
      <q-table :data="sizes ? sizes.items : []" :columns="sizeColumns" row-key="table" dense flat :pagination="{ rowsPerPage: 15, sortBy: 'totalBytes', descending: true }" :rows-per-page-options="[15, 50, 200]" :no-data-label="tr('Дані ще не завантажено')" data-guide-id="db-sizes-table" />
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '../../utils/platformText';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime } from '../../utils/format';

export default {
  name: 'DbMaintenancePage',
  mixins: [apiMixin],
  data () {
    return {
      overview: {}, backups: [], sizes: null, integrity: null, vacuumResult: null, archiveResult: null,
      note: '', busy: '', vacuumMode: 'VACUUM_ANALYZE', archiveYears: 5,
      backupPagination: { rowsPerPage: 10 },
      vacuumOptions: [{ value: 'ANALYZE', label: _tr('ANALYZE (швидко, оновлює статистику)') }, { value: 'VACUUM_ANALYZE', label: _tr('VACUUM + ANALYZE (повне очищення)') }],
      backupColumns: [
        { name: 'createdAt', label: _tr('Створено'), align: 'left' }, { name: 'kind', label: _tr('Тип'), align: 'left' }, { name: 'size', label: _tr('Розмір'), align: 'left' },
        { name: 'tables', label: _tr('Вміст'), align: 'left' }, { name: 'status', label: _tr('Стан'), align: 'left' }, { name: 'verify', label: _tr('Перевірка відновлення'), align: 'left' },
        { name: 'note', label: _tr('Примітка'), align: 'left' }, { name: 'actions', label: '', align: 'right' }
      ],
      sizeColumns: [
        { name: 'table', label: _tr('Таблиця'), field: 'table', align: 'left', sortable: true },
        { name: 'totalBytes', label: _tr('Разом (з індексами)'), field: 'totalBytes', align: 'right', sortable: true, format: v => this.formatBytes(v) },
        { name: 'dataBytes', label: _tr('Дані'), field: 'dataBytes', align: 'right', sortable: true, format: v => this.formatBytes(v) },
        { name: 'estimatedRows', label: _tr('Рядків (оцінка)'), field: 'estimatedRows', align: 'right', sortable: true }
      ]
    };
  },
  created () { this.loadAll(); },
  methods: {
    tr: _tr,
    formatDateTime,
    formatBytes (n) {
      if (n == null) return '—';
      if (n < 1024) return _tr('{0} Б', [n]);
      const units = [_tr('КБ'), _tr('МБ'), _tr('ГБ'), _tr('ТБ')];
      let v = n / 1024; let i = 0;
      while (v >= 1024 && i < units.length - 1) { v /= 1024; i++; }
      return `${v.toFixed(v < 10 ? 1 : 0)} ${units[i]}`;
    },
    kindLabel (k) { return { MANUAL: _tr('За запитом'), SCHEDULED: _tr('За розкладом'), PRE_UPDATE: _tr('Перед оновленням') }[k] || k; },
    async loadAll () {
      const [ov, bk, sz] = await Promise.all([
        this.callApi(() => this.$api.dbOverview()), this.callApi(() => this.$api.dbBackups(), { loading: false }), this.callApi(() => this.$api.dbTableSizes(), { loading: false })
      ]);
      if (ov) this.overview = ov;
      if (bk) this.backups = bk.items || [];
      if (sz) this.sizes = sz;
    },
    async run (key, fn, success) {
      this.busy = key;
      try { return await this.callApi(fn, { success, loading: false }); } finally { this.busy = ''; }
    },
    async createBackup () {
      const res = await this.run('backup', () => this.$api.createDbBackup(this.note));
      if (res) {
        this.note = '';
        if (res.status !== 'OK') this.$q.notify({ type: 'negative', message: _tr('Копію не створено: {0}', [res.error]) }); else this.$q.notify({ type: 'positive', message: _tr('Резервну копію створено') });
        await this.loadAll();
      }
    },
    async verify (row) {
      const res = await this.run('verify-' + row.id, () => this.$api.verifyDbBackup(row.id));
      if (res) {
        this.$q.notify({ type: res.ok ? 'positive' : 'negative', message: res.ok ? _tr('Відновлення успішне: {0} таблиць, {1} рядків', [res.tables, res.rows]) : _tr('Відновлення не вдалося: {0}', [res.problems.join('; ')]) });
        await this.loadAll();
      }
    },
    download (row) { this.$openApiFile(this.$api.dbBackupDownloadUrl(row.id), { download: true }); },
    remove (row) {
      this.$q.dialog({ title: _tr('Видалити копію?'), message: _tr('Файл «{0}» буде видалено з диска сервера без можливості відновлення.', [row.fileName]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { await this.run('delete', () => this.$api.deleteDbBackup(row.id), _tr('Копію видалено')); await this.loadAll(); });
    },
    async runIntegrity () { const res = await this.run('integrity', () => this.$api.dbIntegrity()); if (res) this.integrity = res; },
    async runVacuum () { const res = await this.run('vacuum', () => this.$api.dbVacuum(this.vacuumMode)); if (res) { this.vacuumResult = res; this.loadAll(); } },
    runArchive () {
      this.$q.dialog({ title: _tr('Архівувати журнал аудиту?'), message: _tr('Записи аудиту старші за {0} р. буде перенесено в архівну таблицю (дані не видаляються).', [this.archiveYears]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Архівувати') }, persistent: true })
        .onOk(async () => { const res = await this.run('archive', () => this.$api.dbArchive(this.archiveYears)); if (res) { this.archiveResult = res; this.loadAll(); } });
    }
  }
};
</script>
