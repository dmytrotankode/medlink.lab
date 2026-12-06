<template>
  <div data-testid="ordersPage" data-guide-id="orders-info" class="orders-queue">
    <page-header data-guide-id="dashboard-orders" :title="$tr('Реєстрація направлень')" icon="fas fa-file-medical" :subtitle="$tr('Черга замовлень лабораторії: реєстрація, пошук, статуси, CITO')" :breadcrumbs="[{ label: $tr('Замовлення') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <q-btn data-testid="ordersCreate" data-guide-id="orders-new-button" unelevated color="primary" icon="add" :label="$tr('Нове направлення')" @click="createOpen = true" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <!-- Зона A: фільтри -->
    <div class="medlink-card q-pa-sm q-mb-md">
      <div class="row q-col-gutter-sm items-center">
        <div class="col-12 col-md-3">
          <q-input data-guide-id="orders-search" v-model="filters.search" dense outlined clearable :placeholder="$tr('№ замовлення, ПІБ, штрихкод')" @keyup.enter="applyFilters" @clear="applyFilters">
            <template v-slot:prepend><q-icon name="search" /></template>
          </q-input>
        </div>
        <div class="col-6 col-md-2">
          <q-select data-guide-id="orders-f-status" v-model="filters.status" dense outlined clearable :label="$tr('Статус')" :options="statusOptions" emit-value map-options @input="applyFilters" />
        </div>
        <div class="col-6 col-md-2">
          <q-input data-guide-id="orders-f-from" v-model="filters.from" dense outlined type="date" :label="$tr('З')" stack-label @input="applyFilters" />
        </div>
        <div class="col-6 col-md-2">
          <q-input v-model="filters.to" dense outlined type="date" :label="$tr('По')" stack-label @input="applyFilters" />
        </div>
        <div class="col-6 col-md-2">
          <q-select data-guide-id="orders-f-dept" v-model="filters.departmentId" dense outlined clearable :label="$tr('Відділення')" :options="departmentOptions" emit-value map-options @input="applyFilters" />
        </div>
        <div class="col-6 col-md-2">
          <q-select data-guide-id="orders-f-service" v-model="filters.profileId" dense outlined clearable use-input input-debounce="0" :label="$tr('Послуга')" :options="serviceOptionsShown" emit-value map-options data-testid="ordersServiceFilter" @filter="filterServices" @input="applyFilters" />
        </div>
        <div class="col-6 col-md-2">
          <q-select data-guide-id="orders-f-analyzer" v-model="filters.analyzerId" dense outlined clearable :label="$tr('Аналізатор')" :options="analyzerOptions" emit-value map-options data-testid="ordersAnalyzerFilter" @input="applyFilters" />
        </div>
        <div class="col-12 col-md-1 row items-center justify-end">
          <q-toggle data-guide-id="orders-f-cito" v-model="filters.cito" label="CITO" color="deep-orange-6" keep-color @input="applyFilters" />
        </div>
      </div>
    </div>

    <!-- Зона B: черга -->
    <div class="medlink-card">
      <q-table data-guide-id="orders-table"
        :data="rows"
        :columns="columns"
        row-key="id"
        dense
        flat
        :loading="loading"
        :pagination.sync="pagination"
        :rows-per-page-options="[20, 50, 100]"
        @request="onRequest"
        binary-state-sort
        :no-data-label="$tr('Замовлень не знайдено')"
        :rows-per-page-label="$tr('Рядків на сторінці')"
      >
        <template v-slot:body="props">
          <q-tr data-guide-id="orders-row" :props="props" :class="rowClass(props.row)" class="cursor-pointer" @click="openOrder(props.row)">
            <q-td key="orderNumber" :props="props">
              <span class="text-weight-bold mono">{{ props.row.orderNumber }}</span>
              <q-badge v-if="props.row.isUrgentCito" color="deep-orange-6" label="CITO" class="q-ml-xs" />
            </q-td>
            <q-td key="orderDatetime" :props="props">{{ props.row.orderDatetime | datetime }}</q-td>
            <q-td key="patient" :props="props">
              <div>{{ patientName(props.row) }}</div>
              <div class="text-caption text-grey-7">{{ patientMeta(props.row) }}</div>
            </q-td>
            <q-td key="regNumber" :props="props"><span class="mono">{{ props.row.regNumber || '—' }}</span></q-td>
            <q-td key="tests" :props="props">
              <span class="text-caption">{{ testsSummary(props.row) }}</span>
            </q-td>
            <q-td key="analyzer" :props="props"><span class="text-caption">{{ props.row.analyzersText || '—' }}</span></q-td>
            <q-td key="department" :props="props">{{ departmentName(props.row) }}</q-td>
            <q-td key="totalPrice" :props="props" class="text-right">{{ props.row.totalPrice | money }}</q-td>
            <q-td key="status" :props="props"><status-chip :value="props.row.status" type="order" icon /></q-td>
            <q-td key="actions" :props="props" @click.stop>
              <q-btn data-guide-id="orders-row-open" flat dense round size="sm" icon="open_in_new" color="primary" @click="openOrder(props.row)"><q-tooltip>{{ $tr('Картка замовлення') }}</q-tooltip></q-btn>
              <q-btn data-guide-id="orders-row-print" flat dense round size="sm" icon="print" color="grey-8" @click="printLabels(props.row)"><q-tooltip data-guide-id="order-card-labels">{{ $tr('Етикетки') }}</q-tooltip></q-btn>
            </q-td>
          </q-tr>
        </template>
      </q-table>
    </div>

    <!-- Легенда кольорів -->
    <div class="row q-gutter-md q-mt-sm text-caption text-grey-7 items-center">
      <span><span class="legend-box" style="background:#fff;border:1px solid #ccc" /> {{ $tr('На виконання') }}</span>
      <span><span class="legend-box" style="background:#f3f4f6" /> {{ $tr('Закрито') }}</span>
      <span><span class="legend-box" style="background:#fff8dc" /> {{ $tr('Відмова') }}</span>
      <span><span class="legend-box" style="background:#fde8e8" /> {{ $tr('Скасовано') }}</span>
      <span><span class="legend-box" style="background:#ffe0b2" /> {{ $tr('Прострочено') }}</span>
      <span><span class="legend-box" style="background:#fff;box-shadow: inset 4px 0 0 #d04f45" /> CITO</span>
    </div>

    <create-order-dialog v-model="createOpen" @created="onCreated" />
    <labels-dialog v-model="labelsOpen" :labels="labels" :loading="labelsLoading" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import CreateOrderDialog from './CreateOrderDialog.vue';
import LabelsDialog from '../../../components/common/LabelsDialog.vue';
import { ORDER_STATUS, orderRowClass, toOptions } from '../../../utils/statuses';
import { patientDisplay, genderLabel, ageFromBirthDate, daysAgoIso, todayIso } from '../../../utils/format';

export default {
  name: 'OrdersQueue',
  mixins: [apiMixin],
  components: { CreateOrderDialog, LabelsDialog },
  data () {
    return {
      rows: [],
      createOpen: false,
      labelsOpen: false,
      labels: [],
      labelsLoading: false,
      filters: {
        search: '',
        status: null,
        from: daysAgoIso(7),
        to: todayIso(),
        departmentId: null,
        profileId: null,
        analyzerId: null,
        cito: false
      },
      serviceFilterText: '',
      pagination: { page: 1, rowsPerPage: 20, rowsNumber: 0, sortBy: 'orderDatetime', descending: true },
      statusOptions: toOptions(ORDER_STATUS),
      columns: [
        { name: 'orderNumber', label: _tr('№ замовлення'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'orderDatetime', label: _tr('Дата'), field: 'orderDatetime', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), align: 'left' },
        { name: 'regNumber', label: _tr('Реєстр. №'), align: 'left' },
        { name: 'tests', label: _tr('Дослідження'), align: 'left' },
        { name: 'analyzer', label: _tr('Аналізатор'), align: 'left' },
        { name: 'department', label: _tr('Відділення'), align: 'left' },
        { name: 'totalPrice', label: _tr('Сума'), field: 'totalPrice', align: 'right', sortable: true },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'center', sortable: true },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    departmentOptions () { return this.$store.getters['dictionaries/options']('departments'); },
    departments () { return this.$store.getters['dictionaries/items']('departments'); },
    serviceOptions () { return this.$store.getters['dictionaries/options']('profiles'); },
    serviceOptionsShown () {
      const t = (this.serviceFilterText || '').toLowerCase();
      return t ? this.serviceOptions.filter(o => String(o.label || '').toLowerCase().includes(t)) : this.serviceOptions;
    },
    analyzerOptions () { return (this.$store.state.laboratory.analyzers || []).map(a => ({ value: a.id, label: a.name })); }
  },
  created () {
    if (this.$route.query.cito === 'true') this.filters.cito = true;
    if (this.$route.query.status) this.filters.status = this.$route.query.status;
    if (this.$route.query.create) this.createOpen = true;
    this.$store.dispatch('dictionaries/loadMany', ['departments', 'profiles']);
    if (!this.$store.state.laboratory.analyzers.length) this.$store.dispatch('laboratory/refreshStatus');
    this.load();
  },
  methods: {
    rowClass: orderRowClass,
    patientName (row) { return patientDisplay(row.patient) !== '—' ? patientDisplay(row.patient) : (row.patientName || '—'); },
    patientMeta (row) {
      const p = row.patient || {};
      const age = ageFromBirthDate(p.birthDate);
      return [age !== null ? _tr('{0} р.', [age]) : null, genderLabel(p.gender) !== '—' ? genderLabel(p.gender) : null, p.phone].filter(Boolean).join(' · ');
    },
    /** Послуги направлення (назви, не коди); якщо список порожній — кількість показників */
    testsSummary (row) {
      const names = (row.servicesText || '').split(', ').filter(Boolean);
      if (!names.length) return row.testsTotal ? _tr('{0} показн.', [row.testsTotal]) : '—';
      return names.length > 4 ? `${names.slice(0, 4).join(', ')} +${names.length - 4}` : names.join(', ');
    },
    departmentName (row) {
      if (row.departmentName) return row.departmentName;
      const d = this.departments.find(x => String(x.id) === String(row.departmentId));
      return d ? d.name : '—';
    },
    filterServices (val, update) { update(() => { this.serviceFilterText = val || ''; }); },
    applyFilters () {
      this.pagination.page = 1;
      this.load();
    },
    onRequest (props) {
      this.pagination = { ...this.pagination, ...props.pagination };
      this.load();
    },
    async load () {
      const p = this.pagination;
      const res = await this.callApi(() => this.$api.getOrders({
        status: this.filters.status,
        from: this.filters.from,
        to: this.filters.to,
        cito: this.filters.cito ? true : null,
        departmentId: this.filters.departmentId,
        profileId: this.filters.profileId,
        analyzerId: this.filters.analyzerId,
        search: this.filters.search,
        page: p.page,
        pageSize: p.rowsPerPage,
        sort: p.sortBy,
        dir: p.descending ? 'desc' : 'asc'
      }));
      if (res === undefined) { this.rows = []; return; }
      this.rows = this.asList(res);
      this.pagination.rowsNumber = this.asTotal(res, this.rows.length);
    },
    openOrder (row) {
      this.$router.push({ name: 'lab-order-card', params: { id: row.id } });
    },
    onCreated (order) {
      this.load();
      if (order && order.id) this.$router.push({ name: 'lab-order-card', params: { id: order.id }, query: { labels: 1 } });
    },
    async printLabels (row) {
      this.labelsOpen = true;
      this.labelsLoading = true;
      this.labels = [];
      try {
        const res = await this.$api.orderLabels(row.id);
        this.labels = this.asList(res).map(l => ({ patientName: this.patientName(row), orderNumber: row.orderNumber, ...l }));
      } catch (e) {
        this.notifyError(e);
      } finally {
        this.labelsLoading = false;
      }
    }
  }
};
</script>

<style scoped>
.legend-box { display: inline-block; width: 14px; height: 12px; vertical-align: middle; margin-right: 4px; border-radius: 2px; }
</style>
