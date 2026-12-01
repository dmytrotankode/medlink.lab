<template>
  <div class="courier-routes-page" data-testid="courierRoutesPage">
    <page-header :title="$tr('Маршрути кур\'єра')" icon="fas fa-route" :breadcrumbs="[{ label: $tr('Логістика'), to: { name: 'lab-logistics' } }, { label: $tr('Маршрути кур\'єра') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary" @input="reload">
      <q-tab data-guide-id="courier-tab-routes" v-if="canRead" name="routes" icon="alt_route" :label="$tr('Маршрути')" data-testid="tab-routes" />
      <q-tab data-guide-id="courier-tab-track" v-if="canTrack" name="track" icon="qr_code_scanner" :label="$tr('Контрольні точки')" data-testid="tab-track" />
      <q-tab v-if="canRead" name="map" icon="map" :label="$tr('Карта')" data-testid="tab-map" />
      <q-tab data-guide-id="courier-tab-report" v-if="canRead" name="report" icon="report_problem" :label="$tr('Порушення')" data-testid="tab-report" />
      <q-tab data-guide-id="courier-tab-rejections" v-if="canRead" name="rejections" icon="block" :label="$tr('Відбраковка')" data-testid="tab-rejections" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <q-tab-panel name="routes" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row items-center">
          <div class="col" />
          <q-btn data-guide-id="courier-route-add" unelevated dense color="primary" icon="add" :label="$tr('Новий маршрут')" :disable="!canCreate" data-testid="routeAdd" @click="openRoute()" />
        </div>
        <div class="medlink-card">
          <q-table :data="routes" :columns="routeColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Маршрутів ще немає')" data-testid="routesTable">
            <template v-slot:body-cell-points="props"><q-td :props="props">{{ pointsText(props.row) }}</q-td></template>
            <template v-slot:body-cell-isActive="props"><q-td :props="props"><q-chip dense square :color="props.row.isActive ? 'green-1' : 'grey-3'">{{ props.row.isActive ? $tr('Діє') : $tr('Вимкнено') }}</q-chip></q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn data-guide-id="courier-route-edit" flat dense round size="sm" icon="edit" color="primary" :aria-label="$tr('Редагувати маршрут')" :disable="!canUpdate" @click="openRoute(props.row)"><q-tooltip>{{ $tr('Редагувати') }}</q-tooltip></q-btn>
                <q-btn data-guide-id="courier-route-delete" flat dense round size="sm" icon="delete" color="negative" :aria-label="$tr('Видалити маршрут')" :disable="!canDelete" @click="askDelete(props.row)"><q-tooltip>{{ $tr('Видалити (за наявності маніфестів — вимкнути)') }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <q-tab-panel name="track" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-5"><q-select data-guide-id="courier-manifest-select" v-model="manifestId" :options="manifestOptions" emit-value map-options dense outlined :label="$tr('Маршрутний лист (відправлений)')" data-testid="trackManifest" @input="loadTrack" /></div>
          <div class="col-12 col-md-4"><q-select data-guide-id="courier-manifest-route" v-model="trackRouteId" :options="routeOptions" emit-value map-options clearable dense outlined :label="$tr('Маршрут')" :disable="!manifestId || !canAssign" data-testid="trackRoute" @input="assignRoute" /></div>
          <div class="col-12 col-md-3 text-caption text-grey-7">{{ $tr('Час у дорозі:') }} <b>{{ track && track.transitMinutes != null ? track.transitMinutes + (' ' + $tr('хв')) : '—' }}</b> {{ $tr('(допустимо {0} хв)', [track ? track.maxTransitMinutes : '—']) }}</div>
        </div>
        <div v-if="manifestId" class="medlink-card q-pa-sm q-mb-sm">
          <div class="row q-col-gutter-sm items-center">
            <div class="col-12 col-md-4"><q-select data-guide-id="courier-cp-department" v-model="cp.departmentId" :options="depOptions" emit-value map-options dense outlined :label="$tr('Підрозділ (контрольна точка)')" data-testid="cpDepartment" /></div>
            <div class="col-6 col-md-2"><q-select data-guide-id="courier-cp-kind" v-model="cp.kind" :options="kindOptions" emit-value map-options dense outlined :label="$tr('Тип')" /></div>
            <div class="col-6 col-md-2"><q-input data-guide-id="courier-cp-temp" v-model="cp.temperature" dense outlined label="t°, °C" /></div>
            <div class="col-12 col-md-2"><q-input v-model="cp.note" dense outlined :label="$tr('Примітка')" /></div>
            <div class="col-12 col-md-2 text-right"><q-btn data-guide-id="courier-cp-scan" unelevated color="primary" icon="qr_code_scanner" :label="$tr('Зафіксувати')" :disable="!cp.departmentId || !canScan" :loading="saving" data-testid="cpScan" @click="scan" /></div>
          </div>
        </div>
        <div v-if="track" class="medlink-card">
          <q-banner data-guide-id="courier-track-violation" v-for="v in track.violations" :key="v.code + v.detail" dense class="bg-orange-1 text-deep-orange-9"><template v-slot:avatar><q-icon name="warning" color="deep-orange" /></template>{{ v.label }}: {{ v.detail }}</q-banner>
          <q-table :data="track.checkpoints" :columns="cpColumns" row-key="id" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Контрольних точок ще не відскановано')" data-testid="checkpointsTable">
            <template v-slot:body-cell-scannedAt="props"><q-td :props="props">{{ formatDateTime(props.row.scannedAt) }}</q-td></template>
            <template v-slot:body-cell-kind="props"><q-td :props="props">{{ kindLabel(props.row.kind) }}</q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <q-tab-panel name="map" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-6"><q-select v-model="mapRouteId" :options="routeOptions" emit-value map-options dense outlined :label="$tr('Маршрут')" data-testid="mapRoute" @input="loadGeo" /></div>
          <div v-if="geo" class="col-12 col-md-6 text-caption text-grey-7">{{ $tr('Геоміток: {0}', [geo.total]) }}</div>
        </div>
        <div class="medlink-card q-pa-sm"><route-map :points="geo ? geo.points : []" /></div>
      </q-tab-panel>

      <q-tab-panel name="report" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-6 col-md-2"><q-input data-guide-id="courier-report-from" v-model="filter.from" type="date" dense outlined :label="$tr('З')" @input="loadReport" /></div>
          <div class="col-6 col-md-2"><q-input v-model="filter.to" type="date" dense outlined :label="$tr('По')" @input="loadReport" /></div>
          <div class="col-12 col-md-4"><q-select data-guide-id="courier-report-route" v-model="filter.routeId" :options="routeOptions" emit-value map-options clearable dense outlined :label="$tr('Маршрут')" @input="loadReport" /></div>
          <div class="col-12 col-md-4"><q-toggle data-guide-id="courier-report-only" v-model="filter.onlyViolations" :label="$tr('Лише з порушеннями')" @input="loadReport" /></div>
        </div>
        <div v-if="report" class="medlink-card q-pa-sm q-mb-sm text-caption" data-testid="reportSummary">
          {{ $tr('Маршрутних листів:') }} <b>{{ report.manifests }}</b> {{ $tr('· з порушеннями:') }} <b>{{ report.withViolations }}</b> {{ $tr('· середній час у дорозі:') }} <b>{{ report.avgTransitMinutes != null ? report.avgTransitMinutes + (' ' + $tr('хв')) : '—' }}</b> {{ $tr('· найдовший:') }} <b>{{ report.maxTransitMinutes != null ? report.maxTransitMinutes + (' ' + $tr('хв')) : '—' }}</b>
          <q-chip v-for="c in report.byCode" :key="c.code" dense square color="orange-1" class="q-ml-sm">{{ c.label }}: {{ c.count }}</q-chip>
        </div>
        <div class="medlink-card">
          <q-table data-guide-id="courier-report-table" :data="reportItems" :columns="reportColumns" row-key="manifestId" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Порушень за період немає')" data-testid="reportTable">
            <template v-slot:body-cell-dispatchedAt="props"><q-td :props="props">{{ formatDateTime(props.row.dispatchedAt) }}</q-td></template>
            <template v-slot:body-cell-violations="props"><q-td :props="props"><div v-for="v in props.row.violations" :key="v.code + v.detail" class="text-caption"><b>{{ v.label }}.</b> {{ v.detail }}</div><span v-if="!props.row.violations.length" class="text-grey-6">—</span></q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <q-tab-panel name="rejections" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-6 col-md-2"><q-input data-guide-id="courier-rej-from" v-model="filter.from" type="date" dense outlined :label="$tr('З')" @input="loadRejections" /></div>
          <div class="col-6 col-md-2"><q-input v-model="filter.to" type="date" dense outlined :label="$tr('По')" @input="loadRejections" /></div>
          <div v-if="rejections" class="col-12 col-md-8 text-caption" data-testid="rejSummary">{{ $tr('Проб:') }} <b>{{ rejections.samples }}</b> {{ $tr('· відбраковано:') }} <b>{{ rejections.rejected }}</b> ({{ rejections.rate }}%)</div>
        </div>
        <div v-if="rejections" class="row q-col-gutter-sm">
          <div class="col-12 col-md-4"><div class="medlink-card">
            <q-table data-guide-id="courier-rej-reasons" :title="$tr('За причинами')" :data="rejections.byReason" :columns="reasonColumns" row-key="name" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Відбракованих проб немає')" />
          </div></div>
          <div class="col-12 col-md-4"><div class="medlink-card">
            <q-table data-guide-id="courier-rej-departments" :title="$tr('За підрозділами')" :data="rejections.byDepartment" :columns="depColumns" row-key="name" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Відбракованих проб немає')" />
          </div></div>
          <div class="col-12 col-md-4"><div class="medlink-card">
            <q-table data-guide-id="courier-rej-nurses" :title="$tr('За медсестрами')" :data="rejections.byNurse" :columns="nurseColumns" row-key="employeeId" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Відбракованих проб немає')" />
          </div></div>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <q-dialog v-model="routeDialog" persistent>
      <q-card style="min-width: 640px; max-width: 96vw" data-testid="routeDialog">
        <q-card-section class="text-subtitle1 text-weight-bold">{{ form.id ? ($tr('Маршрут') + ' ') + form.code : $tr('Новий маршрут') }}</q-card-section>
        <q-card-section class="row q-col-gutter-sm">
          <div class="col-4"><q-input data-guide-id="courier-route-code" v-model="form.code" dense outlined :label="$tr('Код *')" :disable="!!form.id" data-testid="routeCode" /></div>
          <div class="col-8"><q-input data-guide-id="courier-route-name" v-model="form.name" dense outlined :label="$tr('Назва *')" data-testid="routeName" /></div>
          <div class="col-5"><courier-select v-model="form.courierName" :label="$tr('Кур\'єр')" data-testid="routeCourierName" @phone="form.courierPhone = $event" @employee="form.courierEmployeeId = $event" /></div>
          <div class="col-4"><q-input v-model="form.courierPhone" dense outlined :label="$tr('Телефон')" /></div>
          <div class="col-3"><q-input data-guide-id="courier-route-transit" v-model.number="form.maxTransitMinutes" dense outlined type="number" :label="$tr('Макс. у дорозі, хв')" :hint="$tr('Порожньо — з налаштувань')" /></div>
          <div class="col-12 text-caption text-grey-8 q-mt-sm">{{ $tr('Пункти маршруту за порядком:') }}</div>
          <div v-for="(p, i) in form.points" :key="i" class="col-12 row q-col-gutter-sm items-center">
            <div class="col-1 text-center text-weight-bold">{{ i + 1 }}</div>
            <div class="col-7"><q-select data-guide-id="courier-route-point-dep" v-model="p.departmentId" :options="depOptions" emit-value map-options dense outlined :label="$tr('Підрозділ')" /></div>
            <div class="col-3"><q-input data-guide-id="courier-route-point-offset" v-model.number="p.plannedOffsetMinutes" dense outlined type="number" :label="$tr('План, хв')" /></div>
            <div class="col-1"><q-btn flat dense round icon="close" color="negative" :aria-label="$tr('Прибрати пункт')" @click="form.points.splice(i, 1)" /></div>
          </div>
          <div class="col-12"><q-btn data-guide-id="courier-route-point-add" flat dense color="primary" icon="add" :label="$tr('Додати пункт')" data-testid="routePointAdd" @click="form.points.push({ departmentId: null, plannedOffsetMinutes: null })" /></div>
          <div v-if="form.id" class="col-12"><q-toggle v-model="form.isActive" :label="$tr('Маршрут діє')" /></div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="courier-route-save" unelevated color="primary" icon="check" :label="$tr('Зберегти')" :disable="!form.code || !form.name" :loading="saving" data-testid="routeSave" @click="saveRoute" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';
import { formatDateTime } from '../../utils/format';
import CourierSelect from '../../components/common/CourierSelect.vue';
import RouteMap from '../../components/common/RouteMap.vue';

const KINDS = { PICKUP: _tr('Забір / відправлення'), STOP: _tr('Проміжна зупинка'), ARRIVAL: _tr('Прибуття') };
const emptyForm = () => ({ id: null, code: '', name: '', courierName: '', courierPhone: '', courierEmployeeId: null, maxTransitMinutes: null, isActive: true, points: [] });
const isoDay = d => d.toISOString().slice(0, 10);

export default {
  name: 'CourierRoutesPage',
  components: { CourierSelect, RouteMap },
  mixins: [apiMixin],
  data () {
    return {
      tab: 'routes', mapRouteId: null, geo: null, routes: [], manifests: [], manifestId: null, track: null, trackRouteId: null, report: null, rejections: null,
      filter: { from: isoDay(new Date(Date.now() - 30 * 86400000)), to: isoDay(new Date()), routeId: null, onlyViolations: true },
      cp: { departmentId: null, kind: 'STOP', temperature: '', note: '' },
      routeDialog: false, form: emptyForm(), saving: false,
      routeColumns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
        { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'courierName', label: _tr('Кур\'єр'), field: r => r.courierName || '—', align: 'left' },
        { name: 'points', label: _tr('Пункти'), align: 'left' },
        { name: 'maxTransitMinutes', label: _tr('Макс. у дорозі'), field: r => (r.maxTransitMinutes ? r.maxTransitMinutes + (' ' + _tr('хв')) : _tr('за налаштуванням')), align: 'left' },
        { name: 'isActive', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      cpColumns: [
        { name: 'scannedAt', label: _tr('Час'), align: 'left' },
        { name: 'departmentName', label: _tr('Підрозділ'), field: 'departmentName', align: 'left' },
        { name: 'kind', label: _tr('Тип'), align: 'left' },
        { name: 'temperature', label: 't°, °C', field: r => (r.temperature != null ? r.temperature : '—'), align: 'left' },
        { name: 'note', label: _tr('Примітка'), field: r => r.note || '—', align: 'left' }
      ],
      reportColumns: [
        { name: 'manifestNumber', label: _tr('Лист'), field: 'manifestNumber', align: 'left', sortable: true },
        { name: 'routeCode', label: _tr('Маршрут'), field: r => r.routeCode || _tr('без маршруту'), align: 'left' },
        { name: 'courierName', label: _tr('Кур\'єр'), field: r => r.courierName || '—', align: 'left' },
        { name: 'dispatchedAt', label: _tr('Відправлено'), align: 'left' },
        { name: 'transitMinutes', label: _tr('У дорозі, хв'), field: r => (r.transitMinutes != null ? r.transitMinutes : '—'), align: 'left', sortable: true },
        { name: 'violations', label: _tr('Порушення'), align: 'left' }
      ],
      reasonColumns: [
        { name: 'name', label: _tr('Причина'), field: 'name', align: 'left' },
        { name: 'count', label: _tr('Проб'), field: 'count', align: 'right' },
        { name: 'percent', label: '%', field: 'percent', align: 'right' }
      ],
      depColumns: [
        { name: 'name', label: _tr('Підрозділ'), field: 'name', align: 'left' },
        { name: 'rejected', label: _tr('Відбраковано'), field: 'rejected', align: 'right' },
        { name: 'rate', label: _tr('% від проб'), field: 'rate', align: 'right' }
      ],
      nurseColumns: [
        { name: 'name', label: _tr('Медсестра'), field: 'name', align: 'left' },
        { name: 'rejected', label: _tr('Відбраковано'), field: 'rejected', align: 'right' },
        { name: 'rate', label: _tr('% від забраних'), field: 'rate', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canRead () { return getOperationAccessLevel(this.rights, 'PreanalyticsRead') > 0; },
    canCreate () { return getOperationAccessLevel(this.rights, 'CourierRouteCreate') > 0; },
    canUpdate () { return getOperationAccessLevel(this.rights, 'CourierRouteUpdate') > 0; },
    canDelete () { return getOperationAccessLevel(this.rights, 'CourierRouteDelete') > 0; },
    canAssign () { return getOperationAccessLevel(this.rights, 'ManifestRouteAssign') > 0; },
    canScan () { return getOperationAccessLevel(this.rights, 'CourierCheckpointScan') > 0; },
    canTrack () { return this.canRead || this.canScan || this.canAssign; },
    depOptions () { return this.$store.getters['dictionaries/options']('departments'); },
    kindOptions () { return Object.keys(KINDS).map(k => ({ value: k, label: KINDS[k] })); },
    routeOptions () { return this.routes.filter(r => r.isActive || r.id === this.filter.routeId).map(r => ({ value: r.id, label: `${r.code} · ${r.name}` })); },
    manifestOptions () { return this.manifests.map(m => ({ value: m.id, label: `${m.manifestNumber} · ${m.courierName || 'кур\'єр не вказаний'}` })); },
    reportItems () { return (this.report && this.report.items) || []; }
  },
  created () {
    if (!this.canRead && this.canTrack) this.tab = 'track';
    this.$store.dispatch('dictionaries/loadMany', ['departments']);
    this.reload();
  },
  methods: {
    formatDateTime,
    kindLabel (k) { return KINDS[k] || k; },
    pointsText (r) { return (r.points || []).map(p => p.departmentName || '—').join(' → ') || '—'; },
    async reload () {
      if (this.canRead && (this.tab === 'routes' || !this.routes.length)) await this.loadRoutes();
      if (this.tab === 'track') await this.loadManifests();
      if (this.tab === 'map' && !this.mapRouteId && this.routes.length) { this.mapRouteId = this.routes[0].id; await this.loadGeo(); }
      if (this.tab === 'report') await this.loadReport();
      if (this.tab === 'rejections') await this.loadRejections();
    },
    async loadRoutes () { const res = await this.callApi(() => this.$api.getCourierRoutes(true)); if (res) this.routes = res; },
    async loadGeo () { this.geo = this.mapRouteId ? await this.callApi(() => this.$api.courierRouteGeo(this.mapRouteId)) : null; },
    async loadManifests () {
      const res = await this.callApi(() => this.$api.getManifests('DISPATCHED'));
      if (res) this.manifests = Array.isArray(res) ? res : (res.items || []);
    },
    async loadTrack () {
      this.track = null; this.trackRouteId = null;
      if (!this.manifestId) return;
      const [t, m] = await Promise.all([
        this.canRead ? this.callApi(() => this.$api.manifestTrack(this.manifestId)) : Promise.resolve(null),
        this.callApi(() => this.$api.getManifest(this.manifestId), { silent: true, loading: false })
      ]);
      if (t) this.track = t;
      this.trackRouteId = (m && m.routeId) || null;
    },
    async assignRoute (routeId) {
      const res = await this.callApi(() => this.$api.assignManifestRoute(this.manifestId, routeId || null), { success: routeId ? _tr('Маршрут призначено') : _tr('Маршрут знято') });
      if (res) this.track = res;
    },
    async scan () {
      this.saving = true;
      try {
        const t = String(this.cp.temperature || '').replace(',', '.');
        this.track = await this.$api.scanCheckpoint(this.manifestId, { departmentId: this.cp.departmentId, kind: this.cp.kind, temperature: t === '' ? null : Number(t), note: this.cp.note || null });
        this.cp = { departmentId: null, kind: 'STOP', temperature: '', note: '' };
        this.notifyOk(_tr('Контрольну точку зафіксовано'));
      } catch (e) { this.notifyError(e); } finally { this.saving = false; }
    },
    async loadReport () {
      const res = await this.callApi(() => this.$api.routeReport({ from: this.filter.from, to: this.filter.to, routeId: this.filter.routeId, onlyViolations: this.filter.onlyViolations }));
      if (res) this.report = res;
    },
    async loadRejections () {
      const res = await this.callApi(() => this.$api.rejectionStats({ from: this.filter.from, to: this.filter.to }));
      if (res) this.rejections = res;
    },
    openRoute (r) {
      this.form = r
        ? { id: r.id, code: r.code, name: r.name, courierName: r.courierName || '', courierPhone: r.courierPhone || '', courierEmployeeId: r.courierEmployeeId || null, maxTransitMinutes: r.maxTransitMinutes, isActive: r.isActive, points: (r.points || []).map(p => ({ departmentId: p.departmentId, plannedOffsetMinutes: p.plannedOffsetMinutes })) }
        : emptyForm();
      const me = this.$store.getters['context/currentEmployee'];
      if (!r && me && this.$store.getters['context/currentRoles'].includes('COURIER')) { this.form.courierName = me.fullName || me.name || ''; this.form.courierPhone = me.phone || ''; }
      this.routeDialog = true;
    },
    async saveRoute () {
      this.saving = true;
      try {
        const body = {
          code: this.form.code, name: this.form.name, courierName: this.form.courierName, courierPhone: this.form.courierPhone, courierEmployeeId: this.form.courierEmployeeId || null, isActive: this.form.isActive,
          maxTransitMinutes: this.form.maxTransitMinutes || null,
          points: this.form.points.filter(p => p.departmentId).map(p => ({ departmentId: p.departmentId, plannedOffsetMinutes: p.plannedOffsetMinutes === '' ? null : p.plannedOffsetMinutes }))
        };
        if (this.form.id) await this.$api.updateCourierRoute(this.form.id, body); else await this.$api.createCourierRoute(body);
        this.routeDialog = false;
        this.notifyOk(_tr('Маршрут збережено'));
        await this.loadRoutes();
      } catch (e) { this.notifyError(e); } finally { this.saving = false; }
    },
    askDelete (r) {
      this.$q.dialog({ title: _tr('Видалити маршрут {0}?', [r.code]), message: _tr('Якщо за маршрутом уже є маршрутні листи, його буде лише вимкнено — історія збережеться.'), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { try { await this.$api.deleteCourierRoute(r.id); this.notifyOk(_tr('Готово')); await this.loadRoutes(); } catch (e) { this.notifyError(e); } });
    }
  }
};
</script>
