<template>
  <div class="reception-page" data-testid="receptionPage">
    <page-header :title="$tr('Прийом проб')" icon="fas fa-inbox" :breadcrumbs="[{ label: $tr('Прийом проб') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="loadLists" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadLists" />

    <div class="row q-col-gutter-md">
      <!-- Сканер + картка проби -->
      <div class="col-12 col-lg-5">
        <div class="medlink-card q-pa-md q-mb-md">
          <q-input
            ref="scan"
            v-model="barcode"
            outlined
            autofocus
            :label="$tr('Відскануйте або введіть штрихкод пробірки')"
            :loading="scanning"
            data-testid="receptionScan"
            @keyup.enter="scan"
          >
            <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
            <template v-slot:append><q-btn flat dense icon="search" @click="scan" /></template>
          </q-input>
        </div>

        <div v-if="order && sample" class="medlink-card q-mb-md" data-testid="receptionCard">
          <div class="medlink-card__title">
            <span><q-icon name="science" class="q-mr-xs" />{{ $tr('Проба') }} <span class="mono">{{ sample.barcode }}</span></span>
            <status-chip :value="sample.status" type="sample" icon data-testid="receptionStatus" />
          </div>
          <div class="q-pa-md">
            <div class="row q-col-gutter-sm">
              <div class="col-7" data-testid="receptionPatient">
                <div class="text-caption text-grey-7">{{ $tr('Пацієнт') }}</div>
                <div class="text-weight-bold">{{ patientName }}</div>
                <div class="text-caption">{{ patientMeta }}</div>
              </div>
              <div class="col-5" data-testid="receptionOrder">
                <div class="text-caption text-grey-7">{{ $tr('Замовлення') }}</div>
                <router-link :to="{ name: 'lab-order-card', params: { id: order.id } }" class="text-primary text-weight-bold">{{ order.orderNumber }}</router-link>
                <q-badge v-if="order.isUrgentCito" color="deep-orange-6" label="CITO" class="q-ml-xs" />
                <div v-if="order.departmentName" class="text-caption">{{ order.departmentName }}</div>
              </div>
              <div class="col-12">
                <div class="text-caption text-grey-7">{{ $tr('Пробірка') }}</div>
                <div class="row items-center no-wrap q-gutter-sm">
                  <div :style="{ background: sample.tubeColor || '#bbb', width: '16px', height: '26px', borderRadius: '3px 3px 8px 8px', border: '1px solid #999' }" />
                  <div><b>{{ sample.tubeTypeName || $tr('Пробірка') }}</b> <span v-if="sample.biomaterialName" class="text-grey-7">· {{ sample.biomaterialName }}</span></div>
                </div>
              </div>
              <div class="col-12">
                <div class="text-caption text-grey-7">{{ $tr('Показники в цій пробі') }}</div>
                <div class="row q-gutter-xs">
                  <q-chip v-for="t in sampleTests" :key="t.id" dense size="sm" color="blue-1" text-color="primary">{{ t.testName || t.testCode }}</q-chip>
                  <span v-if="!sampleTests.length" class="text-grey-6 text-caption">—</span>
                </div>
              </div>
            </div>

            <sample-steps :sample="sample" :registered-at="order.orderDatetime" :analyzer="analyzerName" class="q-mt-md" />

            <div class="row q-gutter-sm q-mt-md">
              <q-btn v-if="awaiting" color="cyan-7" icon="inbox" :label="$tr('Прийняти')" :disable="!can('SampleReceive')" data-testid="receptionAccept" @click="receiveOpen = true" />
              <q-btn v-if="awaiting" flat color="negative" icon="block" :label="$tr('Відхилити')" :disable="!can('SampleReject')" data-testid="receptionReject" @click="rejectOpen = true" />
              <q-btn outline color="teal-7" icon="biotech" :label="$tr('Обробка зразка')" :to="{ name: 'lab-sample-processing', params: { barcode: sample.barcode } }" />
            </div>

            <!-- Направлення показників проби на прилад -->
            <div v-if="received && sampleTests.length && can('OrderReroute')" class="row q-col-gutter-sm items-center q-mt-md" data-testid="receptionRouteBox">
              <div class="col-12 col-sm-7">
                <q-select v-model="analyzerId" :options="analyzerOptions" emit-value map-options outlined dense :label="$tr('Прилад')" :loading="candidatesLoading" data-testid="receptionAnalyzer">
                  <template v-slot:option="scope">
                    <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                      <q-item-section avatar><q-icon name="circle" size="10px" :color="scope.opt.online ? 'positive' : 'grey-5'" /></q-item-section>
                      <q-item-section><q-item-label>{{ scope.opt.label }}</q-item-label></q-item-section>
                    </q-item>
                  </template>
                </q-select>
              </div>
              <div class="col-12 col-sm-5">
                <q-btn unelevated color="primary" icon="precision_manufacturing" :label="$tr('Направити на прилад')" :loading="routing" :disable="!analyzerId || analyzerId === currentAnalyzerId" data-testid="receptionRoute" @click="route" />
              </div>
            </div>
          </div>
        </div>
        <div v-else-if="scanned && !scanning" class="medlink-card q-pa-md q-mb-md">
          <empty-state :title="$tr('Пробу не знайдено')" :hint="$tr('Штрихкод «{0}» відсутній у системі', [scanned])" icon="search_off" />
        </div>
      </div>

      <!-- Списки -->
      <div class="col-12 col-lg-7">
        <div class="medlink-card">
          <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8">
            <q-tab name="awaiting" :label="$tr('Очікують прийому ({0})', [awaitingList.length])" icon="local_shipping" data-testid="receptionTabAwaiting" />
            <q-tab name="received" :label="$tr('Прийнято сьогодні ({0})', [receivedList.length])" icon="inbox" data-testid="receptionTabReceived" />
          </q-tabs>
          <q-separator />
          <q-table
            :data="tab === 'awaiting' ? awaitingList : receivedList"
            :columns="tab === 'awaiting' ? awaitingColumns : receivedColumns"
            row-key="id"
            dense flat
            :loading="loading"
            :pagination.sync="pagination"
            :rows-per-page-options="[15, 30, 100]"
            :no-data-label="$tr('Проб немає')"
            data-testid="receptionTable"
          >
            <template v-slot:body="props">
              <q-tr :props="props" :class="{ 'bg-blue-1': sample && props.row.barcode === sample.barcode }" :data-testid="'receptionRow-' + props.row.barcode">
                <q-td v-for="col in props.cols" :key="col.name" :props="props">
                  <a v-if="col.name === 'barcode'" href="#" class="mono text-weight-bold text-primary" @click.prevent="scanBarcode(props.row.barcode)">{{ props.row.barcode }}</a>
                  <status-chip v-else-if="col.name === 'status'" :value="props.row.status" type="sample" dense />
                  <template v-else>{{ col.value }}</template>
                </q-td>
              </q-tr>
            </template>
          </q-table>
        </div>
      </div>
    </div>

    <receive-sample-dialog v-model="receiveOpen" :samples="sample ? [sample] : []" @received="onReceived" />
    <reject-sample-dialog v-model="rejectOpen" :samples="sample ? [sample] : []" @rejected="onReceived" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import canMixin from '../../mixins/canMixin';
import ReceiveSampleDialog from '../../components/samples/ReceiveSampleDialog.vue';
import RejectSampleDialog from '../../components/samples/RejectSampleDialog.vue';
import SampleSteps from '../../components/samples/SampleSteps.vue';
import { patientDisplay, genderLabel, ageFromBirthDate, formatDateTime, formatTime } from '../../utils/format';

/** Прийом проб у лабораторії: скан пробірки → пацієнт і замовлення → прийом (бракераж) → прилад. Кожна дія — з часом і виконавцем. */
export default {
  name: 'SampleReception',
  mixins: [apiMixin, canMixin],
  components: { ReceiveSampleDialog, RejectSampleDialog, SampleSteps },
  data () {
    return {
      barcode: '',
      scanned: '',
      scanning: false,
      order: null,
      sample: null,
      awaitingList: [],
      receivedList: [],
      tab: 'awaiting',
      receiveOpen: false,
      rejectOpen: false,
      candidates: [],
      candidatesLoading: false,
      analyzerId: null,
      routing: false,
      receiveFromPending: false,
      pagination: { rowsPerPage: 15 },
      awaitingColumns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => r.patientName || '—', align: 'left' },
        { name: 'order', label: _tr('№ замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'biomaterial', label: _tr('Біоматеріал'), field: r => r.biomaterialName || '—', align: 'left' },
        { name: 'tube', label: _tr('Пробірка'), field: r => r.tubeTypeName || '—', align: 'left' },
        { name: 'collectedAt', label: _tr('Забрано'), field: r => formatDateTime(r.collectedAt), align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' }
      ],
      receivedColumns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => r.patientName || '—', align: 'left' },
        { name: 'order', label: _tr('№ замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'biomaterial', label: _tr('Біоматеріал'), field: r => r.biomaterialName || '—', align: 'left' },
        { name: 'receivedAt', label: _tr('Прийнято'), field: r => formatTime(r.receivedAt), align: 'left' },
        { name: 'receivedBy', label: _tr('Виконавець'), field: r => r.receivedByName || '—', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' }
      ]
    };
  },
  computed: {
    awaiting () { return !!this.sample && (['COLLECTED', 'IN_TRANSIT'].includes(this.sample.status) || (this.receiveFromPending && this.sample.status === 'PENDING')); },
    received () { return !!this.sample && !!this.sample.receivedAt && !['PENDING', 'COLLECTED', 'IN_TRANSIT', 'REJECTED'].includes(this.sample.status); },
    patientName () {
      if (!this.order) return '';
      const p = patientDisplay(this.order.patient);
      return p !== '—' ? p : (this.order.patientName || this.sample.patientName || '');
    },
    patientMeta () {
      const p = (this.order && this.order.patient) || {};
      const age = ageFromBirthDate(p.birthDate);
      return [age !== null ? _tr('{0} р.', [age]) : null, genderLabel(p.gender) !== '—' ? genderLabel(p.gender) : null].filter(Boolean).join(' · ');
    },
    sampleTests () { return this.order && this.sample ? (this.order.tests || []).filter(t => t.sampleId === this.sample.id && t.status !== 'REJECTED') : []; },
    /** Прилад, на який уже направлено показники проби (undefined — крок «Прилад» не показується до прийому). */
    currentAnalyzerId () { const t = this.sampleTests.find(x => x.assignedAnalyzerId); return t ? t.assignedAnalyzerId : null; },
    analyzerName () {
      if (!this.received) return undefined;
      const t = this.sampleTests.find(x => x.assignedAnalyzerId);
      return t ? (t.analyzerName || '') : '';
    },
    analyzerOptions () { return this.candidates.filter(c => c.available !== false).map(c => ({ value: c.analyzerId, label: c.name, online: c.online })); }
  },
  created () {
    this.loadLists();
    this.$api.labSettings().then(s => { this.receiveFromPending = !!(s && (s.receiveAllowsUncollected || s.skipReceptionSources)); }).catch(() => {});
    if (this.$route.query.barcode) { this.barcode = this.$route.query.barcode; this.scan(); }
  },
  methods: {
    startOfToday () { const d = new Date(); d.setHours(0, 0, 0, 0); return d.toISOString(); },
    async loadLists () {
      this.loading = true;
      const results = await Promise.allSettled([
        this.$api.getSamples({ status: 'COLLECTED,IN_TRANSIT', pageSize: 200 }),
        this.$api.getSamples({ receivedFrom: this.startOfToday(), pageSize: 200 })
      ]);
      if (results[0].status === 'fulfilled') this.awaitingList = this.asList(results[0].value);
      if (results[1].status === 'fulfilled') this.receivedList = this.asList(results[1].value);
      const failed = results.find(r => r.status === 'rejected');
      this.apiError = failed && !this.apiOffline ? failed.reason.userMessage : null;
      this.loading = false;
    },
    scanBarcode (code) { this.barcode = code; this.scan(); },
    async scan () {
      const code = (this.barcode || '').trim();
      if (!code) return;
      this.scanning = true;
      this.scanned = code;
      if (!(this.sample && this.sample.barcode === code)) { this.order = null; this.sample = null; this.candidates = []; this.analyzerId = null; }
      try {
        const order = await this.$api.orderByBarcode(code);
        this.order = order;
        this.sample = (order.samples || []).find(s => s.barcode === code || s.externalBarcode === code) || null;
        if (this.received) this.loadCandidates();
      } catch (e) {
        this.order = null; this.sample = null;
        if (e.apiStatus !== 404) this.notifyError(e);
      } finally {
        this.scanning = false;
        this.$nextTick(() => { if (this.$refs.scan) this.$refs.scan.select(); });
      }
    },
    async onReceived () {
      const code = this.sample && this.sample.barcode;
      await this.loadLists();
      if (code) { this.barcode = code; await this.scan(); }
      this.tab = 'received';
    },
    /** Кандидати-прилади для показників проби: поточний прилад, інакше перший на зв'язку. */
    async loadCandidates () {
      const first = this.sampleTests[0];
      if (!first || !this.can('OrderReroute')) return;
      this.candidatesLoading = true;
      try {
        const r = await this.$api.analyzerCandidates(first.id);
        this.candidates = (r && r.candidates) || [];
        const pick = this.candidates.find(c => c.current) || this.candidates.find(c => c.online && c.available !== false) || this.candidates.find(c => c.available !== false);
        this.analyzerId = pick ? pick.analyzerId : null;
      } catch (e) {
        this.candidates = [];
      } finally {
        this.candidatesLoading = false;
      }
    },
    async route () {
      if (!this.order || !this.analyzerId) return;
      this.routing = true;
      try {
        const res = await this.$api.rerouteOrder(this.order.id, this.analyzerId, _tr('Направлено при прийомі проби'), this.sampleTests.map(t => t.id));
        this.notifyOk(_tr('Пробу {0} направлено: {1}', [this.sample.barcode, (res && res.analyzer) || '']));
        await this.scan();
      } catch (e) {
        this.notifyError(e);
      } finally {
        this.routing = false;
      }
    }
  }
};
</script>
