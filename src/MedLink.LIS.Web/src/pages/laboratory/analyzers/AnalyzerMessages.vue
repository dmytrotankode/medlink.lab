<template>
  <div class="messages-page" data-testid="messagesPage">
    <page-header :title="$tr('Журнал обміну з аналізаторами')" icon="fas fa-exchange-alt" :subtitle="$tr('Сирі повідомлення ASTM / HL7 / TEXT, напрямок, статус парсингу, кількість результатів')" :breadcrumbs="[{ label: $tr('Аналізатори'), to: { name: 'lab-analyzers' } }, { label: $tr('Журнал обміну') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-toggle v-model="autoRefresh" :label="$tr('Автооновлення 15 с')" dense />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-4"><q-select data-guide-id="anmessages-analyzer" v-model="analyzerId" dense outlined :label="$tr('Аналізатор')" :options="analyzerOptions" emit-value map-options @input="applyFilter" /></div>
      <div class="col-6 col-md-2"><q-select data-guide-id="anmessages-direction" v-model="direction" dense outlined clearable :label="$tr('Напрямок')" :options="[{ value: 'IN', label: $tr('Вхідні (IN)') }, { value: 'OUT', label: $tr('Вихідні (OUT)') }]" emit-value map-options /></div>
      <div class="col-6 col-md-2"><q-select data-guide-id="anmessages-parsed" v-model="parsed" dense outlined clearable :label="$tr('Парсинг')" :options="[{ value: true, label: $tr('Успішний') }, { value: false, label: $tr('З помилкою') }]" emit-value map-options /></div>
      <div class="col-12 col-md-4"><q-input data-guide-id="anmessages-search" v-model="search" dense outlined clearable :placeholder="$tr('Пошук у тексті повідомлення')"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
    </div>

    <div class="row q-col-gutter-md">
      <div class="col-12 col-lg-7">
        <div class="medlink-card">
          <q-table :data="filtered" :columns="columns" row-key="id" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]" @request="onRequest" :no-data-label="$tr('Повідомлень немає')" data-testid="messagesTable">
            <template v-slot:body="props">
              <q-tr data-guide-id="anmessages-row" :props="props" :class="{ 'row-selected': active && active.id === props.row.id, 'bg-red-1': props.row.parsedOk === false }" class="cursor-pointer" @click="active = props.row">
                <q-td key="receivedAt" :props="props">{{ props.row.receivedAt | datetime }}</q-td>
                <q-td key="analyzer" :props="props">{{ analyzerName(props.row.analyzerId) }}</q-td>
                <q-td key="direction" :props="props"><q-badge :color="props.row.direction === 'IN' ? 'teal-6' : 'indigo-5'" :label="props.row.direction === 'IN' ? $tr('← Вхідне') : $tr('Вихідне →')" /></q-td>
                <q-td key="protocol" :props="props">{{ protocolLabel(props.row.protocol) }}</q-td>
                <q-td key="parsedOk" :props="props" class="text-center"><q-icon :name="props.row.parsedOk ? 'check_circle' : 'error'" :color="props.row.parsedOk ? 'positive' : 'negative'" /></q-td>
                <q-td key="resultsCount" :props="props" class="text-center">{{ props.row.resultsCount }}</q-td>
                <q-td key="preview" :props="props" class="mono text-caption ellipsis" style="max-width: 260px">{{ (props.row.rawText || '').slice(0, 80) }}</q-td>
              </q-tr>
            </template>
          </q-table>
        </div>
      </div>
      <div class="col-12 col-lg-5">
        <div class="medlink-card" data-testid="rawViewer">
          <div class="medlink-card__title"><span>{{ $tr('Сирий текст') }}</span><span v-if="active" class="text-caption text-grey-6">{{ active.receivedAt | datetime }} · {{ protocolLabel(active.protocol) }}</span></div>
          <div v-if="active" class="q-pa-sm">
            <q-banner v-if="active.error" dense rounded class="bg-red-1 text-negative q-mb-sm">{{ active.error }}</q-banner>
            <div class="row q-gutter-xs q-mb-sm">
              <q-btn dense flat size="sm" icon="content_copy" :label="$tr('Копіювати')" @click="copy(active.rawText)" />
              <q-btn data-guide-id="anmessages-to-sim" dense flat size="sm" icon="science" :label="$tr('У симулятор')" :to="{ name: 'lab-analyzers' }" />
              <q-toggle data-guide-id="anmessages-control" v-model="showControl" dense :label="$tr('Показати керуючі символи')" size="sm" />
            </div>
            <pre class="mono bg-grey-2 q-pa-sm rounded-borders" style="white-space: pre-wrap; word-break: break-all; font-size: 12px; max-height: 60vh; overflow: auto">{{ rendered }}</pre>
          </div>
          <empty-state v-else :title="$tr('Оберіть повідомлення')" icon="article" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { copyToClipboard } from '../../../utils/format';

const CONTROL = { '\x05': '<ENQ>', '\x06': '<ACK>', '\x15': '<NAK>', '\x02': '<STX>', '\x03': '<ETX>', '\x17': '<ETB>', '\x04': '<EOT>', '\r': '<CR>\n', '\n': '<LF>', '\x0b': '<VT>', '\x1c': '<FS>' };

export default {
  name: 'AnalyzerMessages',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], analyzerId: null, direction: null, parsed: null, search: '', active: null, showControl: true, autoRefresh: false, timer: null,
      pagination: { page: 1, rowsPerPage: 50, rowsNumber: 0 },
      columns: [
        { name: 'receivedAt', label: _tr('Час'), field: 'receivedAt', align: 'left' },
        { name: 'analyzer', label: _tr('Аналізатор'), align: 'left' },
        { name: 'direction', label: _tr('Напрямок'), align: 'left' },
        { name: 'protocol', label: _tr('Протокол'), field: 'protocol', align: 'left' },
        { name: 'parsedOk', label: _tr('Парсинг'), align: 'center' },
        { name: 'resultsCount', label: _tr('Результатів'), align: 'center' },
        { name: 'preview', label: _tr('Фрагмент'), align: 'left' }
      ]
    };
  },
  computed: {
    analyzers () { return this.$store.state.laboratory.analyzers; },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: `${a.name} (${a.code})` })); },
    filtered () {
      const s = (this.search || '').toLowerCase();
      return this.rows.filter(r => (!this.direction || r.direction === this.direction) && (this.parsed === null || this.parsed === undefined || !!r.parsedOk === this.parsed) && (!s || (r.rawText || '').toLowerCase().includes(s)));
    },
    rendered () {
      const t = this.active ? (this.active.rawText || '') : '';
      if (!this.showControl) return t;
      return t.replace(/[\x00-\x1f]/g, ch => CONTROL[ch] || `<0x${ch.charCodeAt(0).toString(16).padStart(2, '0')}>`);
    }
  },
  watch: {
    autoRefresh (v) { if (v) this.timer = setInterval(() => this.load(), 15000); else if (this.timer) { clearInterval(this.timer); this.timer = null; } }
  },
  async created () {
    if (!this.analyzers.length) await this.$store.dispatch('laboratory/refreshStatus');
    this.analyzerId = this.$route.query.analyzerId || (this.analyzers[0] && this.analyzers[0].id) || null;
    this.load();
  },
  beforeDestroy () { if (this.timer) clearInterval(this.timer); },
  methods: {
    protocolLabel (p) { return p === 'ASTM_ASK' ? _tr('ASTM (запит завдань)') : p; },
    analyzerName (id) { const a = this.analyzers.find(x => x.id === id); return a ? a.name : (id ? String(id).slice(0, 8) : '—'); },
    copy (t) { copyToClipboard(t || '').then(() => this.notifyOk(_tr('Скопійовано'))); },
    applyFilter () { this.pagination.page = 1; this.load(); },
    onRequest (props) { this.pagination = { ...this.pagination, ...props.pagination }; this.load(); },
    async load () {
      if (!this.analyzerId) { this.rows = []; return; }
      const res = await this.callApi(() => this.$api.analyzerMessages(this.analyzerId, { page: this.pagination.page, pageSize: this.pagination.rowsPerPage }), { silent: this.autoRefresh });
      if (res === undefined) return;
      this.rows = this.asList(res);
      this.pagination.rowsNumber = this.asTotal(res, this.rows.length);
    }
  }
};
</script>
