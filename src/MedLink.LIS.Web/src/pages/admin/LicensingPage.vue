<template>
  <div class="licensing-page" data-testid="licensingPage">
    <page-header :title="tr('Ліцензування й облік')" icon="fas fa-id-card" :subtitle="tr('Облік підключень, користувачів і приладів. Технічних обмежень немає — лише облік і договірні показники')" :breadcrumbs="[{ label: tr('Адміністрування') }, { label: tr('Ліцензування й облік') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="lic-refresh" @click="load" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <q-banner dense class="bg-blue-1 text-blue-10 q-mb-sm" data-guide-id="lic-policy"><template v-slot:avatar><q-icon name="info" color="primary" /></template>{{ data.policy }}</q-banner>

    <q-banner v-for="(w, i) in data.warnings || []" :key="i" dense class="bg-orange-1 text-orange-10 q-mb-xs" data-guide-id="lic-warning">
      <template v-slot:avatar><q-icon name="warning" color="orange" /></template>{{ tr('{0} — це інформація для договірних розрахунків, роботу системи не обмежено.', [w]) }}
    </q-banner>

    <div class="row q-col-gutter-sm q-mb-sm" data-guide-id="lic-counters">
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Підключено зараз') }}</div><div class="text-h5" data-testid="licConcurrent">{{ usage.concurrentNow }}</div><div class="text-caption">{{ tr('вікно {0} хв', [usage.sessionWindowMinutes]) }}</div></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Пік сьогодні / за 30 днів') }}</div><div class="text-h5">{{ usage.peakToday }} / {{ usage.peak30Days }}</div></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Активні співробітники') }}</div><div class="text-h5">{{ usage.registeredUsers }}</div></div></div>
      <div class="col-6 col-md-3"><div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ tr('Прилади / коннектори') }}</div><div class="text-h5">{{ usage.activeAnalyzers }} / {{ usage.connectors }}</div></div></div>
    </div>

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-4">
        <div class="medlink-card" data-guide-id="lic-contract">
          <div class="medlink-card__title"><span>{{ tr('Договірні показники') }}</span></div>
          <q-list dense class="q-pa-sm">
            <q-item><q-item-section>{{ tr('Користувачів') }}</q-item-section><q-item-section side>{{ contract.maxUsers || tr('не задано') }}</q-item-section></q-item>
            <q-item><q-item-section>{{ tr('Одночасних підключень') }}</q-item-section><q-item-section side>{{ contract.maxConnections || tr('не задано') }}</q-item-section></q-item>
            <q-item><q-item-section>{{ tr('Приладів') }}</q-item-section><q-item-section side>{{ contract.maxAnalyzers || tr('не задано') }}</q-item-section></q-item>
            <q-item v-if="contract.holder"><q-item-section>{{ tr('Ліцензіат') }}</q-item-section><q-item-section side>{{ contract.holder }}</q-item-section></q-item>
            <q-item v-if="contract.validTo"><q-item-section>{{ tr('Діє до') }}</q-item-section><q-item-section side>{{ contract.validTo }}</q-item-section></q-item>
          </q-list>
          <div class="text-caption text-grey-7 q-pa-sm">{{ tr('Значення задаються в налаштуваннях сервера (Lab:License:*) і не впливають на роботу ЛІС.') }}</div>
        </div>
      </div>
      <div class="col-12 col-md-8">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ tr('Використання за 30 днів') }}</span></div>
          <q-table :data="data.daily || []" :columns="columns" row-key="day" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="tr('Даних ще немає')" data-guide-id="lic-daily" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '../../utils/platformText';
import apiMixin from '../../mixins/apiMixin';
import { formatDate } from '../../utils/format';

export default {
  name: 'LicensingPage',
  mixins: [apiMixin],
  data () {
    return {
      data: {},
      columns: [
        { name: 'day', label: _tr('Дата'), field: 'day', align: 'left', format: v => formatDate(v) },
        { name: 'peakConcurrent', label: _tr('Пік одночасних підключень'), field: 'peakConcurrent', align: 'right' },
        { name: 'distinctUsers', label: _tr('Різних користувачів'), field: 'distinctUsers', align: 'right' },
        { name: 'requests', label: _tr('Запитів'), field: 'requests', align: 'right' }
      ]
    };
  },
  computed: {
    usage () { return this.data.usage || {}; },
    contract () { return this.data.contract || {}; }
  },
  created () { this.load(); },
  methods: {
    tr: _tr,
    async load () {
      const res = await this.callApi(() => this.$api.licensing());
      if (res) this.data = res;
    }
  }
};
</script>
