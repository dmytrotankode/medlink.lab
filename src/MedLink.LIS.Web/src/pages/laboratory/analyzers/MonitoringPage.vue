<template>
  <div class="monitoring-page" data-testid="monitoringPage">
    <page-header :title="tr('Моніторинг')" icon="fas fa-heartbeat" :subtitle="tr('Шлюз приладів, резервні копії та сповіщення адміністратору')" :breadcrumbs="[{ label: tr('Аналізатори'), to: { name: 'lab-analyzers' } }, { label: tr('Моніторинг') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn v-if="canManage" data-guide-id="monitoring-check" unelevated dense color="primary" icon="health_and_safety" :label="tr('Перевірити зараз')" :loading="checking" data-testid="monitoringCheck" @click="check" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="status" class="row q-col-gutter-md q-mb-md">
      <div class="col-12 col-md-6">
        <div class="medlink-card" data-guide-id="monitoring-gateway" data-testid="monitoringGateway">
          <div class="medlink-card__title"><span><q-icon name="router" class="q-mr-xs" />{{ tr('Шлюз приладів') }}</span>
            <q-badge :color="gatewayColor" :label="status.gateway.label" />
          </div>
          <div class="q-pa-sm text-body2">
            {{ tr('Коннекторів на зв’язку:') }} <b>{{ status.gateway.connectorsOnline }}</b> {{ tr('з {0}; приладів на зв’язку:', [status.gateway.connectorsTotal]) }} <b>{{ status.gateway.analyzersOnline }}</b> {{ tr('з {0}.', [status.gateway.analyzersActive]) }}
          </div>
          <q-markup-table flat dense separator="horizontal">
            <thead><tr><th class="text-left">{{ tr('Коннектор') }}</th><th class="text-left">{{ tr('Стан') }}</th><th class="text-right">{{ tr('Heartbeat, с тому') }}</th><th class="text-right">{{ tr('У буфері') }}</th></tr></thead>
            <tbody>
              <tr v-for="c in status.gateway.connectors" :key="c.id">
                <td>{{ c.name }}</td>
                <td><q-badge :color="c.isOnline ? 'positive' : 'negative'" :label="c.isOnline ? tr('На зв’язку') : tr('Немає зв’язку')" /></td>
                <td class="text-right">{{ c.heartbeatAgeSec == null ? '—' : c.heartbeatAgeSec }}</td>
                <td class="text-right" :class="{ 'text-negative text-bold': c.bufferedCount >= status.thresholds.bufferThreshold }">{{ c.bufferedCount }}</td>
              </tr>
              <tr v-if="!status.gateway.connectors.length"><td colspan="4" class="text-grey-6">{{ tr('Коннекторів ще немає') }}</td></tr>
            </tbody>
          </q-markup-table>
        </div>
      </div>
      <div class="col-12 col-md-6">
        <div class="medlink-card" data-guide-id="monitoring-backup" data-testid="monitoringBackup">
          <div class="medlink-card__title"><span><q-icon name="backup" class="q-mr-xs" />{{ tr('Резервні копії БД') }}</span>
            <q-badge :color="backupColor" :label="backupLabel" />
          </div>
          <div class="q-pa-sm text-body2">
            <div>{{ status.backup.message }}</div>
            <div v-if="status.backup.configured" class="text-caption text-grey-7 q-mt-xs">
              {{ tr('Остання копія: {0}', [fmt(status.backup.lastBackupAt)]) }}<span v-if="status.backup.lastBackupSizeBytes"> ({{ mb(status.backup.lastBackupSizeBytes) }})</span>{{ tr('. Перевірка відновлення: {0}', [fmt(status.backup.lastVerifyAt)]) }}<span v-if="status.backup.verifiedTables"> {{ tr('— {0} таблиць, {1} рядків', [status.backup.verifiedTables, status.backup.verifiedRows]) }}</span>.
            </div>
            <div class="text-caption text-grey-7 q-mt-sm">
              {{ tr('Пороги: буфер від {0} елементів, прилад без зв’язку понад {1} хв, копія старша за {2} год, перевірка відновлення — раз на {3} дн. Метрики Prometheus: {4}.', [status.thresholds.bufferThreshold, status.thresholds.analyzerStoppedMinutes, status.thresholds.backupMaxAgeHours, status.thresholds.verifyMaxAgeDays, status.metricsEnabled ? tr('увімкнено (/metrics, за токеном)') : tr('вимкнено (задайте Monitoring:MetricsToken)')]) }}
            </div>
          </div>
        </div>
      </div>
    </div>

    <div class="medlink-card" data-guide-id="monitoring-alerts">
      <div class="medlink-card__title"><span><q-icon name="notifications_active" class="q-mr-xs" />{{ tr('Сповіщення адміністратору') }}</span>
        <q-toggle v-model="onlyOpen" dense :label="tr('Лише відкриті')" data-testid="monitoringOnlyOpen" @input="loadAlerts" />
      </div>
      <q-table :data="alerts" :columns="columns" row-key="id" dense flat :pagination="{ rowsPerPage: 15 }" :loading="loading" :no-data-label="tr('Сповіщень немає — усе працює')" data-testid="monitoringAlerts">
        <template v-slot:body-cell-severity="props">
          <q-td :props="props"><q-badge :color="props.row.severity === 'CRITICAL' ? 'negative' : 'warning'" :text-color="props.row.severity === 'CRITICAL' ? 'white' : 'dark'" :label="props.row.severity === 'CRITICAL' ? tr('Критично') : tr('Увага')" /></q-td>
        </template>
        <template v-slot:body-cell-state="props">
          <q-td :props="props"><q-badge :color="props.row.isOpen ? 'orange-8' : 'grey-6'" :label="props.row.isOpen ? tr('Відкрите') : tr('Закрите')" /></q-td>
        </template>
        <template v-slot:body-cell-mail="props">
          <q-td :props="props">{{ mailLabel(props.row.notifyStatus) }}<q-tooltip v-if="props.row.notifyError">{{ props.row.notifyError }}</q-tooltip></q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props">
            <q-btn v-if="canManage && !props.row.acknowledgedAt" flat dense no-caps size="sm" color="primary" :label="tr('Побачено')" data-guide-id="monitoring-ack" :data-testid="`monitoringAck-${props.row.id}`" @click="ack(props.row)" />
            <span v-else class="text-caption text-grey-6">{{ tr('Побачено {0}', [fmt(props.row.acknowledgedAt)]) }}</span>
          </q-td>
        </template>
      </q-table>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '../../../utils/platformText';
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

export default {
  name: 'MonitoringPage',
  mixins: [apiMixin],
  data () {
    return {
      status: null, alerts: [], onlyOpen: true, loading: false, checking: false,
      columns: [
        { name: 'severity', label: _tr('Рівень'), field: 'severity', align: 'left' },
        { name: 'kind', label: _tr('Подія'), field: 'kindLabel', align: 'left' },
        { name: 'message', label: _tr('Опис'), field: 'message', align: 'left', style: 'white-space: normal' },
        { name: 'raisedAt', label: _tr('Виявлено'), field: r => this.fmt(r.raisedAt), align: 'left' },
        { name: 'state', label: _tr('Стан'), field: 'isOpen', align: 'left' },
        { name: 'mail', label: _tr('Лист'), field: 'notifyStatus', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'MonitoringManage'); },
    gatewayColor () { return { OK: 'positive', PARTIAL: 'warning', DOWN: 'negative' }[this.status.gateway.level] || 'grey-6'; },
    backupColor () { return { OK: 'positive', PROBLEM: 'negative' }[this.status.backup.level] || 'grey-6'; },
    backupLabel () { return { OK: _tr('У нормі'), PROBLEM: _tr('Проблема'), NOT_CONFIGURED: _tr('Не відстежується') }[this.status.backup.level] || this.status.backup.level; }
  },
  created () { this.load(); },
  methods: {
    tr: _tr,
    mailLabel (s) { return { SENT: _tr('Лист надіслано'), FAILED: _tr('Помилка відправки'), NOT_CONFIGURED: _tr('Пошту не налаштовано') }[s] || '—'; },
    fmt (v) {
      if (!v) return '—';
      const s = String(v);
      return new Date(/[zZ]$|[+-]\d\d:?\d\d$/.test(s) ? s : s + 'Z').toLocaleString('uk-UA');
    },
    mb (n) { return n >= 1048576 ? _tr('{0} МБ', [(n / 1048576).toFixed(1)]) : _tr('{0} КБ', [Math.max(1, Math.round(n / 1024))]); },
    async load () {
      const st = await this.callApi(() => this.$api.monitoringStatus());
      if (st) this.status = st;
      await this.loadAlerts();
    },
    async loadAlerts () {
      const res = await this.callApi(() => this.$api.monitoringAlerts(this.onlyOpen), { loading: false });
      if (res) this.alerts = this.asList(res);
    },
    async check () {
      this.checking = true;
      const r = await this.callApi(() => this.$api.monitoringCheck(), { loading: false });
      this.checking = false;
      if (r) { this.notifyOk(_tr('Перевірено: нових сповіщень {0}, закрито {1}, відкритих {2}', [r.raised, r.resolved, r.open])); this.load(); }
    },
    async ack (row) {
      const r = await this.callApi(() => this.$api.monitoringAck(row.id), { loading: false });
      if (r) this.loadAlerts();
    }
  }
};
</script>
