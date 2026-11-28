<template>
  <div class="fleet-page" data-testid="fleetPage">
    <page-header :title="tr('Парк приладів')" icon="fas fa-microscope" :subtitle="tr('Звірка переліку приладів замовника з каталогом профілів коннектора')" :breadcrumbs="[{ label: tr('Адміністрування') }, { label: tr('Парк приладів') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="fl-refresh" @click="loadChecks" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadChecks" />

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-4">
        <div class="medlink-card" data-guide-id="fl-form">
          <div class="medlink-card__title"><span>{{ tr('Нова звірка') }}</span></div>
          <div class="q-pa-sm q-gutter-sm">
            <q-file v-model="file" dense outlined :label="tr('CSV з переліком приладів')" accept=".csv,.txt" data-guide-id="fl-file" @input="readFile" />
            <q-input v-model="name" dense outlined :label="tr('Назва звірки')" maxlength="256" data-guide-id="fl-name" />
            <div class="row q-gutter-sm">
              <q-btn unelevated color="primary" icon="fact_check" :label="tr('Звірити')" :disable="!csv" :loading="running" data-guide-id="fl-run" data-testid="flRun" @click="run" />
              <q-btn flat color="primary" icon="download" :label="tr('Шаблон CSV')" data-guide-id="fl-template" @click="downloadTemplate" />
            </div>
            <div class="text-caption text-grey-7">{{ tr('Колонки: name; manufacturer; code; interface; virtual_com; serial; qty; protocol; notes. Така сама звірка в командному рядку: LabConnector fleet-check файл.csv.') }}</div>
          </div>
        </div>
        <div class="medlink-card q-mt-sm" data-guide-id="fl-history">
          <div class="medlink-card__title"><span>{{ tr('Попередні звірки') }}</span></div>
          <q-list dense separator class="q-pa-sm">
            <q-item v-for="c in checks" :key="c.id" data-guide-id="fl-check" clickable @click="open(c.id)">
              <q-item-section><q-item-label>{{ c.name }}</q-item-label><q-item-label caption>{{ tr('{0} · приладів {1}', [formatDateTime(c.createdAt), c.devices]) }}</q-item-label></q-item-section>
            </q-item>
            <q-item v-if="!checks.length"><q-item-section class="text-grey-7">{{ tr('Звірок ще не було') }}</q-item-section></q-item>
          </q-list>
        </div>
      </div>

      <div class="col-12 col-md-8">
        <div v-if="result" class="medlink-card" data-guide-id="fl-result">
          <div class="medlink-card__title row items-center"><span>{{ result.name }}</span><q-space />
            <q-btn v-if="result.id" flat dense color="primary" icon="download" :label="tr('Звіт CSV')" data-guide-id="fl-report" @click="downloadReport" />
          </div>
          <div class="row q-col-gutter-sm q-pa-sm" data-guide-id="fl-summary">
            <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ tr('Приладів') }}</div><div class="text-h5">{{ result.summary.devices }}</div></div>
            <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ tr('Є профіль') }}</div><div class="text-h5 text-positive">{{ result.summary.profileFound }}</div></div>
            <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ tr('Потрібен USB-віртуальний COM') }}</div><div class="text-h5 text-orange">{{ result.summary.needsUsbVcom }}</div></div>
            <div class="col-6 col-md-3"><div class="text-caption text-grey-7">{{ tr('Немає профілю') }}</div><div class="text-h5 text-negative">{{ result.summary.noProfile }}</div></div>
          </div>
          <q-table :data="result.items" :columns="columns" row-key="line" dense flat :pagination="{ rowsPerPage: 15 }" data-guide-id="fl-table">
            <template v-slot:body-cell-status="props">
              <q-td :props="props"><q-badge :color="statusColor(props.row.status)" :label="statusLabel(props.row.status)" /></q-td>
            </template>
            <template v-slot:body-cell-passport="props">
              <q-td :props="props"><q-btn v-if="result.id" flat dense icon="print" :title="tr('Паспорт приладу')" data-guide-id="fl-passport" @click="passport(props.row.line)" /></q-td>
            </template>
          </q-table>
        </div>
        <div v-else class="medlink-card q-pa-md text-grey-7">{{ tr('Завантажте CSV і натисніть «Звірити» — для кожного приладу буде показано, чи є профіль у коннекторі і чи потрібен віртуальний COM для USB.') }}</div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '../../utils/platformText';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime, downloadBlob } from '../../utils/format';

export default {
  name: 'FleetCheckPage',
  mixins: [apiMixin],
  data () {
    return {
      file: null, csv: '', fileName: '', name: '', running: false, result: null, checks: [],
      columns: [
        { name: 'line', label: _tr('Рядок'), field: 'line', align: 'left' }, { name: 'name', label: _tr('Прилад'), field: 'name', align: 'left' }, { name: 'interface', label: _tr('Інтерфейс'), field: r => r.interface || '—', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' }, { name: 'profileCode', label: _tr('Профіль'), field: r => r.profileCode ? `${r.profileCode} (${r.matchScore}%)` : '—', align: 'left' },
        { name: 'recommendation', label: _tr('Рекомендація'), field: 'recommendation', align: 'left', style: 'white-space: normal; min-width: 260px' }, { name: 'passport', label: '', field: 'line', align: 'right' }
      ]
    };
  },
  created () { this.loadChecks(); },
  methods: {
    tr: _tr,
    formatDateTime,
    // код статусу приходить з сервера (PROFILE_FOUND | NO_PROFILE | NEEDS_USB_VCOM), підпис — зі словника інтерфейсу
    statusLabel (s) { return { PROFILE_FOUND: _tr('Є профіль'), NO_PROFILE: _tr('Немає профілю'), NEEDS_USB_VCOM: _tr('Потрібен USB-віртуальний COM') }[s] || s; },
    statusColor (s) { return { PROFILE_FOUND: 'positive', NO_PROFILE: 'negative', NEEDS_USB_VCOM: 'orange' }[s] || 'grey'; },
    async loadChecks () {
      const res = await this.callApi(() => this.$api.fleetChecks(), { loading: false });
      if (res) this.checks = res.items || [];
    },
    readFile (f) {
      this.csv = ''; this.fileName = f ? f.name : '';
      if (!f) return;
      const reader = new FileReader();
      reader.onload = () => { this.csv = String(reader.result || ''); if (!this.name) this.name = _tr('Звірка: {0}', [f.name]); };
      reader.readAsText(f, 'utf-8');
    },
    async run () {
      this.running = true;
      try {
        const res = await this.callApi(() => this.$api.fleetRun({ name: this.name, fileName: this.fileName, csv: this.csv }), { loading: false, success: _tr('Звірку виконано') });
        if (res) { this.result = res; await this.loadChecks(); }
      } finally { this.running = false; }
    },
    async open (id) {
      const res = await this.callApi(() => this.$api.fleetCheck(id));
      if (res) this.result = res;
    },
    async downloadTemplate () {
      const t = await this.callApi(() => this.$api.fleetTemplate());
      if (t) downloadBlob(new Blob(['﻿' + t.csv], { type: 'text/csv;charset=utf-8' }), t.fileName);
    },
    async downloadReport () {
      const blob = await this.callApi(() => this.$api.fleetReportCsv(this.result.id));
      if (blob) downloadBlob(blob, 'fleet-check.csv');
    },
    async passport (line) {
      const html = await this.callApi(() => this.$api.fleetPassportHtml(this.result.id, line));
      if (!html) return;
      const w = window.open('', '_blank');
      if (w) { w.document.open(); w.document.write(html); w.document.close(); }
    }
  }
};
</script>
