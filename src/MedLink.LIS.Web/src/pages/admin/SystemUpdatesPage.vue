<template>
  <div class="updates-page" data-testid="systemUpdatesPage">
    <page-header :title="tr('Версія й оновлення')" icon="fas fa-sync-alt" :subtitle="tr('Поточна версія, список змін, перевірка й підготовка оновлення, журнал оновлень')" :breadcrumbs="[{ label: tr('Адміністрування') }, { label: tr('Версія й оновлення') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="upd-refresh" @click="loadAll" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadAll" />

    <q-banner v-if="info.pendingUpdate" class="bg-orange-1 text-orange-10 q-mb-sm" data-guide-id="upd-pending">
      <template v-slot:avatar><q-icon name="hourglass_top" color="orange" /></template>
      {{ tr('Оновлення до') }} <b>{{ info.pendingUpdate.version }}</b> {{ tr('підготовлено, резервну копію створено. Запустіть на сервері скрипт') }} <code>apply-update</code> {{ tr('із пакета розгортання — він зупинить службу, розгорне пакет і запустить ЛІС.') }}
      <template v-slot:action><q-btn flat color="negative" :label="tr('Скасувати підготовку')" :loading="busy === 'cancel'" data-guide-id="upd-cancel" @click="cancelStaged" /></template>
    </q-banner>

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-5">
        <div class="medlink-card q-pa-sm" data-guide-id="upd-current">
          <div class="text-caption text-grey-7">{{ tr('Поточна версія') }}</div>
          <div class="text-h5" data-testid="currentVersion">{{ info.version || '—' }}</div>
          <div class="text-caption q-mt-xs">{{ tr('Збірка: {0} · .NET {1} · {2}', [info.buildDate ? formatDateTime(info.buildDate) : '—', info.dotnet, info.database]) }}</div>
          <div class="text-caption">{{ tr('Міграцій БД застосовано: {0}', [info.appliedMigrations]) }}<span v-if="info.pendingMigrations && info.pendingMigrations.length" class="text-negative"> {{ tr('· очікують: {0}', [info.pendingMigrations.length]) }}</span></div>
          <q-btn unelevated dense color="primary" icon="travel_explore" :label="tr('Перевірити нову версію')" class="q-mt-sm" :loading="busy === 'check'" data-guide-id="upd-check" data-testid="updCheck" @click="check" />
          <div v-if="!info.feedConfigured" class="text-caption text-grey-7 q-mt-xs">{{ tr('Сервер оновлень не налаштований: пакети беруться з каталогу {0}.', [info.packageDir]) }}</div>
        </div>
        <div class="medlink-card q-mt-sm" data-guide-id="upd-changes">
          <div class="medlink-card__title"><span>{{ tr('Список змін') }}</span></div>
          <div class="q-pa-sm" style="max-height: 320px; overflow: auto">
            <div v-for="c in info.changes || []" :key="c.version" class="q-mb-sm">
              <div class="text-weight-bold">{{ c.version }} <span class="text-grey-7 text-weight-regular">{{ c.date }}</span></div>
              <ul class="q-my-xs q-pl-md"><li v-for="(i, k) in c.items" :key="k">{{ i }}</li></ul>
            </div>
            <div v-if="!(info.changes || []).length" class="text-grey-6">{{ tr('Файл змін відсутній') }}</div>
          </div>
        </div>
      </div>

      <div class="col-12 col-md-7">
        <div class="medlink-card" data-guide-id="upd-available">
          <div class="medlink-card__title"><span>{{ tr('Доступні оновлення') }}</span></div>
          <div v-if="!checkResult" class="q-pa-sm text-grey-6">{{ tr('Натисніть «Перевірити нову версію».') }}</div>
          <div v-else class="q-pa-sm">
            <q-banner v-if="checkResult.feedError" dense class="bg-red-1 text-red-9 q-mb-sm">{{ checkResult.feedError }}</q-banner>
            <div v-if="!checkResult.available.length" class="text-positive">{{ tr('Встановлено найновішу версію.') }}</div>
            <q-list v-else separator>
              <q-item v-for="p in checkResult.available" :key="p.name + p.version">
                <q-item-section>
                  <q-item-label class="text-weight-bold">{{ tr('Версія {0}', [p.version]) }} <q-badge outline color="blue-grey" :label="p.source === 'FEED' ? tr('сервер оновлень') : tr('локальний пакет')" /></q-item-label>
                  <q-item-label caption>{{ p.name }} · {{ p.releaseDate || '' }}<span v-if="p.minVersion"> {{ tr('· потребує версії не нижче {0}', [p.minVersion]) }}</span></q-item-label>
                  <ul class="q-my-xs q-pl-md"><li v-for="(c, k) in p.changes" :key="k">{{ c }}</li></ul>
                  <q-item-label v-if="p.sha256" caption class="mono">SHA-256: {{ p.sha256 }}</q-item-label>
                </q-item-section>
                <q-item-section side>
                  <q-btn unelevated dense color="primary" icon="system_update_alt" :label="tr('Підготувати')" :disable="!!info.pendingUpdate" :loading="busy === 'install-' + p.version" data-guide-id="upd-install" @click="install(p)">
                    <q-tooltip>{{ tr('Створить резервну копію й підготує оновлення для скрипта сервера') }}</q-tooltip>
                  </q-btn>
                </q-item-section>
              </q-item>
            </q-list>
          </div>
        </div>

        <div class="medlink-card q-mt-sm">
          <div class="medlink-card__title row items-center"><span>{{ tr('Журнал оновлень') }}</span><q-space />
            <q-select v-model="kind" :options="kindOptions" emit-value map-options clearable dense outlined :label="tr('Тип')" style="width: 200px" data-guide-id="upd-journal-kind" @input="loadJournal" />
          </div>
          <q-table :data="journal" :columns="journalColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="tr('Записів немає')" data-guide-id="upd-journal" data-testid="updJournal">
            <template v-slot:body="props">
              <q-tr :props="props">
                <q-td key="startedAt" :props="props">{{ formatDateTime(props.row.startedAt) }}</q-td>
                <q-td key="kind" :props="props"><q-badge :color="kindColor(props.row.kind)" :label="kindLabel(props.row.kind)" /></q-td>
                <q-td key="versions" :props="props">{{ props.row.fromVersion || '—' }} → {{ props.row.toVersion || '—' }}</q-td>
                <q-td key="result" :props="props">
                  {{ props.row.message }}
                  <div v-if="props.row.migrations" class="text-caption text-grey-7">{{ tr('Міграції: {0}', [props.row.migrations]) }}</div>
                  <q-badge v-if="props.row.dataPreserved === true" color="positive" :label="tr('дані збережено')" />
                  <q-badge v-if="props.row.dataPreserved === false" color="negative" :label="tr('кількість даних зменшилась')" />
                </q-td>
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

export default {
  name: 'SystemUpdatesPage',
  mixins: [apiMixin],
  data () {
    return {
      info: {}, checkResult: null, journal: [], kind: null, busy: '',
      kindOptions: [{ value: 'CHECK', label: _tr('Перевірки') }, { value: 'STAGED', label: _tr('Підготовлені') }, { value: 'APPLIED', label: _tr('Застосовані') }, { value: 'FAILED', label: _tr('Невдалі') }],
      journalColumns: [
        { name: 'startedAt', label: _tr('Час'), align: 'left' }, { name: 'kind', label: _tr('Подія'), align: 'left' },
        { name: 'versions', label: _tr('Версії'), align: 'left' }, { name: 'result', label: _tr('Результат'), align: 'left' }
      ]
    };
  },
  created () { this.loadAll(); },
  methods: {
    tr: _tr,
    formatDateTime,
    kindLabel (k) { return { CHECK: _tr('Перевірка'), STAGED: _tr('Підготовлено'), APPLIED: _tr('Застосовано'), FAILED: _tr('Помилка') }[k] || k; },
    kindColor (k) { return { CHECK: 'blue-grey', STAGED: 'orange', APPLIED: 'positive', FAILED: 'negative' }[k] || 'grey'; },
    async loadAll () {
      const info = await this.callApi(() => this.$api.systemVersion());
      if (info) this.info = info;
      await this.loadJournal();
    },
    async loadJournal () {
      const res = await this.callApi(() => this.$api.updatesJournal({ kind: this.kind, pageSize: 100 }), { loading: false });
      if (res) this.journal = res.items || [];
    },
    async check () {
      this.busy = 'check';
      try { const res = await this.callApi(() => this.$api.updatesCheck(), { loading: false }); if (res) { this.checkResult = res; await this.loadJournal(); } } finally { this.busy = ''; }
    },
    install (p) {
      this.$q.dialog({
        title: _tr('Підготувати оновлення до {0}?', [p.version]),
        message: _tr('Спершу буде створено резервну копію даних. Після цього скрипт на сервері зупинить службу ЛІС, розгорне пакет і запустить її знову; міграції БД виконаються автоматично.'),
        cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Підготувати') }, persistent: true
      }).onOk(async () => {
        this.busy = 'install-' + p.version;
        try {
          const res = await this.callApi(() => this.$api.updatesInstall(p.source === 'FEED' && !p.downloaded ? { version: p.version } : { packageName: p.name }), { loading: false });
          if (res) { this.$q.notify({ type: 'positive', message: _tr('Оновлення підготовлено. Запустіть скрипт apply-update на сервері.') }); await this.loadAll(); }
        } finally { this.busy = ''; }
      });
    },
    async cancelStaged () {
      this.busy = 'cancel';
      try { await this.callApi(() => this.$api.updatesCancel(), { loading: false, success: _tr('Підготовку скасовано') }); await this.loadAll(); } finally { this.busy = ''; }
    }
  }
};
</script>
