<template>
  <div class="phlebotomy-page" data-testid="phlebotomyPage">
    <page-header :title="$tr('Пункт забору біоматеріалу')" icon="fas fa-syringe" :breadcrumbs="[{ label: $tr('Пункт забору') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="loadLists" />
      <q-btn :disable="!can('OrderCreate')" unelevated color="primary" icon="add" :label="$tr('Нове направлення')" @click="createOpen = true" />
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
            data-testid="scanInput"
            @keyup.enter="scan"
          >
            <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
            <template v-slot:append><q-btn flat dense icon="search" @click="scan" /></template>
          </q-input>
        </div>

        <div v-if="order && sample" class="medlink-card q-mb-md" data-testid="sampleCard">
          <div class="medlink-card__title">
            <span><q-icon name="science" class="q-mr-xs" />{{ $tr('Проба') }} <span class="mono">{{ sample.barcode }}</span></span>
            <status-chip :value="sample.status" type="sample" icon data-testid="sampleStatus" />
          </div>
          <div class="q-pa-md">
            <div class="row q-col-gutter-sm">
              <div class="col-7">
                <div class="text-caption text-grey-7">{{ $tr('Пацієнт') }}</div>
                <div class="text-weight-bold">{{ patientName }}</div>
                <div class="text-caption">{{ patientMeta }}</div>
              </div>
              <div class="col-5">
                <div class="text-caption text-grey-7">{{ $tr('Замовлення') }}</div>
                <router-link :to="{ name: 'lab-order-card', params: { id: order.id } }" class="text-primary text-weight-bold">{{ order.orderNumber }}</router-link>
                <q-badge v-if="order.isUrgentCito" color="deep-orange-6" label="CITO" class="q-ml-xs" />
              </div>
              <div class="col-12">
                <div class="text-caption text-grey-7">{{ $tr('Пробірка') }}</div>
                <div class="row items-center no-wrap q-gutter-sm">
                  <div :style="{ background: tubeColor, width: '16px', height: '26px', borderRadius: '3px 3px 8px 8px', border: '1px solid #999' }" />
                  <div><b>{{ tubeName }}</b> <span class="text-grey-7">· {{ biomaterialName }}</span></div>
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
            <sample-steps :sample="sample" :registered-at="order.orderDatetime" class="q-mt-md" />
            <div v-if="orderTubePlan.length > 1" class="q-mt-md" data-testid="orderTubePlan">
              <div class="text-caption text-grey-7">{{ $tr('Усі пробірки замовлення в порядку забору') }}</div>
              <tube-plan-list :items="orderTubePlan" :active-key="sample.id" />
            </div>
            <div data-guide-id="phlebotomy-more" class="row q-gutter-sm q-mt-md">
              <q-btn data-guide-id="phlebotomy-collect-btn" color="teal-6" icon="colorize" :label="$tr('Забір за чек-листом')" :disable="!can('SampleCollect') || sample.status !== 'PENDING'" data-testid="collectBtn" @click="collectOpen = true" />
              <q-btn color="primary" icon="print" :label="$tr('Друк етикетки')" data-testid="printLabelAgent" @click="printSampleLabel(sample.barcode, { patientName, orderNumber: order.orderNumber })" />
              <q-btn outline color="primary" icon="label" :label="$tr('Етикетка')" @click="showLabel(sample.barcode)" />
              <q-btn data-guide-id="phlebotomy-card-btn" outline color="grey-8" icon="edit" :label="$tr('Картка')" @click="editSample(sample)" />
              <q-btn data-guide-id="phlebotomy-proc-btn" outline color="teal-7" icon="biotech" :label="$tr('Обробка зразка')" :to="{ name: 'lab-sample-processing', params: { barcode: sample.barcode } }" />
              <q-btn :disable="!can('SampleReject')" data-guide-id="phlebotomy-reject-btn" flat color="negative" icon="block" :label="$tr('Відхилити')" @click="rejectOpen = true" />
            </div>
          </div>
        </div>
        <div v-else-if="scanned && !scanning" class="medlink-card q-pa-md q-mb-md">
          <empty-state :title="$tr('Пробу не знайдено')" :hint="$tr('Штрихкод «{0}» відсутній у системі', [scanned])" icon="search_off" />
        </div>

        <!-- Етикетка -->
        <div v-if="label" class="medlink-card q-pa-md" data-testid="labelPreview">
          <div data-guide-id="phlebotomy-label-btn" class="section-title">{{ $tr('Етикетка') }}</div>
          <label-sticker :label="label" />
          <div class="row justify-center q-gutter-sm q-mt-sm">
            <q-btn dense color="primary" icon="print" :label="$tr('Друк етикетки')" :disable="!label.zpl" @click="printLabelsViaAgent([label])" />
            <q-btn dense outline color="grey-8" icon="open_in_full" :label="$tr('Перегляд / SVG')" @click="labelsOpen = true" />
          </div>
        </div>
      </div>

      <!-- Списки -->
      <div class="col-12 col-lg-7">
        <div class="medlink-card">
          <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8">
            <q-tab data-guide-id="phlebotomy-tab-pending" name="pending" :label="$tr('Очікують забору ({0})', [pending.length])" icon="hourglass_empty" />
            <q-tab data-guide-id="phlebotomy-tab-collected" name="collected" :label="$tr('Забрано сьогодні ({0})', [collectedToday.length])" icon="colorize" />
            <q-tab v-if="can('SampleReceive')" name="series" :label="$tr('Прийом серії')" icon="playlist_add_check" data-testid="tabSeries" />
          </q-tabs>
          <q-separator />
          <div v-if="tab === 'series'" class="q-pa-md" data-testid="seriesPanel">
            <barcode-scanner :label="$tr('Скануйте пробірки підряд')" @scan="receiveOne" />
            <div class="q-mt-sm text-caption">{{ $tr('Прийнято: {0} · помилок: {1}', [seriesOk, seriesFail]) }}</div>
            <q-list dense separator class="q-mt-xs series-list">
              <q-item v-for="(r, i) in series" :key="i" :data-testid="'series-' + r.barcode">
                <q-item-section avatar><q-icon :name="r.ok ? 'check_circle' : 'error'" :color="r.ok ? 'positive' : 'negative'" /></q-item-section>
                <q-item-section><q-item-label class="mono">{{ r.barcode }}</q-item-label><q-item-label v-if="r.message" caption>{{ r.message }}</q-item-label></q-item-section>
              </q-item>
            </q-list>
          </div>
          <q-table v-else data-guide-id="phlebotomy-samples-table"
            :data="tab === 'pending' ? pending : collectedToday"
            :columns="columns"
            row-key="id"
            dense flat
            :loading="loading"
            :pagination.sync="pagination"
            :rows-per-page-options="[15, 30, 100]"
            :no-data-label="$tr('Проб немає')"
            data-testid="samplesTable"
          >
            <template v-slot:body-cell-barcode="props">
              <q-td :props="props"><a href="#" class="mono text-weight-bold text-primary" @click.prevent="scanBarcode(props.row.barcode)">{{ props.row.barcode }}</a></q-td>
            </template>
            <template v-slot:body-cell-status="props">
              <q-td :props="props"><status-chip :value="props.row.status" type="sample" /></q-td>
            </template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn flat dense round size="sm" icon="colorize" color="teal-6" :disable="!can('SampleCollect') || props.row.status !== 'PENDING'" @click="quickCollect(props.row)"><q-tooltip>{{ $tr('Забір') }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="print" color="primary" @click="printSampleLabel(props.row.barcode, { patientName: props.row.patientName, orderNumber: props.row.orderNumber })"><q-tooltip>{{ $tr('Друк етикетки') }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="label" color="grey-8" @click="showLabel(props.row.barcode)"><q-tooltip>{{ $tr('Етикетка (перегляд)') }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="edit" color="primary" @click="editSample(props.row)"><q-tooltip>{{ $tr('Картка проби') }}</q-tooltip></q-btn>
                <q-btn flat dense round size="sm" icon="open_in_new" color="primary" :disable="!props.row.orderId" @click="$router.push({ name: 'lab-order-card', params: { id: props.row.orderId } })"><q-tooltip>{{ $tr('Замовлення') }}</q-tooltip></q-btn>
                <q-btn :disable="!can('SampleDelete')" flat dense round size="sm" icon="delete" color="grey-7" @click="askDelete(props.row)"><q-tooltip>{{ $tr('Видалити') }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </div>
    </div>

    <collect-sample-dialog v-model="collectOpen" :sample="sample || quickSample" :patient-name="patientName" @collected="onCollected" />
    <reject-sample-dialog v-model="rejectOpen" :samples="sample ? [sample] : []" @rejected="afterChange" />
    <sample-edit-dialog v-model="sampleEditOpen" :sample="editing || {}" @saved="afterChange" />
    <labels-dialog v-model="labelsOpen" :labels="label ? [label] : []" />
    <create-order-dialog v-model="createOpen" @created="onCreated" />
    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити пробу')" :message="$tr('Пробу {0} буде видалено.', [editing && editing.barcode])" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDelete" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import canMixin from '../../mixins/canMixin';
import LabelSticker from '../../components/common/LabelSticker.vue';
import LabelsDialog from '../../components/common/LabelsDialog.vue';
import CollectSampleDialog from '../../components/samples/CollectSampleDialog.vue';
import RejectSampleDialog from '../../components/samples/RejectSampleDialog.vue';
import SampleEditDialog from '../../components/samples/SampleEditDialog.vue';
import CreateOrderDialog from './orders/CreateOrderDialog.vue';
import TubePlanList from '../../components/samples/TubePlanList.vue';
import SampleSteps from '../../components/samples/SampleSteps.vue';
import { TUBE_PLAN_REASONS } from '../../utils/statuses';
import labelPrintMixin from '../../mixins/labelPrintMixin';
import { patientDisplay, genderLabel, ageFromBirthDate, formatDateTime, todayIso, toIsoDate } from '../../utils/format';

export default {
  name: 'PhlebotomyStation',
  mixins: [apiMixin, labelPrintMixin, canMixin],
  components: { TubePlanList, SampleSteps, LabelSticker, LabelsDialog, CollectSampleDialog, RejectSampleDialog, SampleEditDialog, CreateOrderDialog },
  data () {
    return {
      barcode: '',
      scanned: '',
      scanning: false,
      order: null,
      sample: null,
      quickSample: null,
      label: null,
      pending: [],
      collected: [],
      tab: 'pending',
      series: [],
      collectOpen: false, rejectOpen: false, sampleEditOpen: false, labelsOpen: false, createOpen: false, deleteOpen: false,
      editing: null,
      pagination: { rowsPerPage: 15 },
      columns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => r.patientName || patientDisplay(r.patient), align: 'left' },
        { name: 'order', label: _tr('№ замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'tube', label: _tr('Пробірка'), field: r => r.tubeName || (r.tube && r.tube.name) || this.tubeNameById(r.tubeTypeId), align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' },
        { name: 'collectedAt', label: _tr('Забрано'), field: r => formatDateTime(r.collectedAt), align: 'left' },
        { name: 'collectedBy', label: _tr('Виконавець'), field: r => r.collectedByName || '', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    seriesOk () { return this.series.filter(r => r.ok).length; },
    seriesFail () { return this.series.filter(r => !r.ok).length; },
    collectedToday () {
      const today = todayIso();
      return this.collected.filter(s => !s.collectedAt || toIsoDate(s.collectedAt) === today);
    },
    patientName () { return this.order ? (patientDisplay(this.order.patient) !== '—' ? patientDisplay(this.order.patient) : (this.order.patientName || '')) : (this.quickSample && this.quickSample.patientName) || ''; },
    patientMeta () {
      const p = (this.order && this.order.patient) || {};
      const age = ageFromBirthDate(p.birthDate);
      return [age !== null ? _tr('{0} р.', [age]) : null, genderLabel(p.gender) !== '—' ? genderLabel(p.gender) : null, p.phone].filter(Boolean).join(' · ');
    },
    tube () { return this.sample ? ((this.sample.tube && typeof this.sample.tube === 'object') ? this.sample.tube : this.$store.getters['dictionaries/byId']('tube-types', this.sample.tubeTypeId)) : null; },
    tubeName () { return (this.tube && this.tube.name) || (this.sample && this.sample.tubeName) || _tr('Пробірка'); },
    tubeColor () { return (this.tube && this.tube.colorCode) || '#bbb'; },
    biomaterialName () {
      const b = this.sample ? this.$store.getters['dictionaries/byId']('biomaterials', this.sample.biomaterialTypeId) : null;
      return (b && b.name) || (this.sample && this.sample.biomaterialName) || '';
    },
    orderTubePlan () {
      if (!this.order) return [];
      return (this.order.samples || []).filter(s => !s.parentSampleId)
        .slice().sort((a, b) => a.groupNumb - b.groupNumb)
        .map((s, i) => {
          const tube = this.$store.getters['dictionaries/byId']('tube-types', s.tubeTypeId) || {};
          return {
            key: s.id, index: i + 1, color: s.tubeColor || tube.colorCode, tubeName: s.tubeTypeName || tube.name, biomaterialName: s.biomaterialName,
            tests: (s.testCodes || []).map(code => ({ code, name: this.orderTestNames[code] })), usedVolumeMl: s.plannedVolumeMl, capacityMl: s.capacityMl,
            reasonTexts: (s.planReasons || []).map(r => TUBE_PLAN_REASONS[r] || r), isSeparate: (s.planReasons || []).includes('SEPARATE_REQUIRED'),
            inversionsCount: tube.inversionsCount, barcode: s.barcode, status: s.status
          };
        });
    },
    sampleTests () { return this.order && this.sample ? (this.order.tests || []).filter(t => t.sampleId === this.sample.id) : []; },
    orderTestNames () { const m = {}; ((this.order && this.order.tests) || []).forEach(t => { if (t.testCode && t.testName) m[t.testCode] = t.testName; }); return m; }
  },
  created () {
    this.$store.dispatch('dictionaries/loadMany', ['tube-types', 'biomaterials']);
    this.loadLists();
    if (this.$route.query.barcode) { this.barcode = this.$route.query.barcode; this.scan(); }
  },
  methods: {
    tubeNameById (id) { const t = this.$store.getters['dictionaries/byId']('tube-types', id); return t ? t.name : '—'; },
    async loadLists () {
      const results = await Promise.allSettled([
        this.$api.getSamples({ status: 'PENDING' }),
        this.$api.getSamples({ status: 'COLLECTED' })
      ]);
      if (results[0].status === 'fulfilled') this.pending = this.asList(results[0].value);
      if (results[1].status === 'fulfilled') this.collected = this.asList(results[1].value);
      const failed = results.find(r => r.status === 'rejected');
      if (failed && !this.apiOffline) this.apiError = failed.reason.userMessage;
      else this.apiError = null;
    },
    scanBarcode (code) { this.barcode = code; this.scan(); },
    async scan () {
      const code = (this.barcode || '').trim();
      if (!code) return;
      this.scanning = true;
      this.scanned = code;
      // повторне читання тієї самої проби (після забору) не прибирає картку з екрана — змінюються лише статус і кроки
      if (!(this.sample && this.sample.barcode === code)) { this.order = null; this.sample = null; this.label = null; }
      try {
        const order = await this.$api.orderByBarcode(code);
        this.order = order;
        this.sample = (order.samples || []).find(s => s.barcode === code) || null;
        if (this.sample) this.showLabel(code, true);
      } catch (e) {
        this.order = null; this.sample = null; this.label = null;
        if (e.apiStatus !== 404) this.notifyError(e);
      } finally {
        this.scanning = false;
        this.$nextTick(() => { if (this.$refs.scan) this.$refs.scan.select(); });
      }
    },
    async showLabel (code, silent) {
      try {
        const l = await this.$api.sampleLabel(code);
        this.label = { patientName: this.patientName, orderNumber: this.order && this.order.orderNumber, ...l };
      } catch (e) {
        this.label = null;
        if (!silent) this.notifyError(e);
      }
    },
    /** Потоковий прийом у лабораторії: кожен скан одразу приймає пробірку; звуковий відгук відрізняє успіх від помилки. */
    async receiveOne (code) {
      let entry;
      try {
        await this.$api.receiveSample(code, {});
        entry = { barcode: code, ok: true, message: '' };
        this.beep(true);
      } catch (e) {
        entry = { barcode: code, ok: false, message: e.userMessage || _tr('Помилка') };
        this.beep(false);
      }
      this.series.unshift(entry);
    },
    beep (ok) {
      try {
        const Ctx = window.AudioContext || window.webkitAudioContext;
        if (!Ctx) return;
        this.audio = this.audio || new Ctx();
        const osc = this.audio.createOscillator();
        const gain = this.audio.createGain();
        osc.frequency.value = ok ? 880 : 220;
        gain.gain.value = 0.1;
        osc.connect(gain); gain.connect(this.audio.destination);
        osc.start(); osc.stop(this.audio.currentTime + (ok ? 0.12 : 0.4));
      } catch (e) { /* звук недоступний */ }
    },
    quickCollect (row) {
      this.quickSample = row;
      this.sample = null; this.order = null;
      this.collectOpen = true;
    },
    async onCollected () {
      await this.loadLists();
      const code = (this.sample && this.sample.barcode) || (this.quickSample && this.quickSample.barcode);
      // картка проби лишається на екрані: видно новий статус і крок «Забрано» з часом і виконавцем (етикетка — кнопкою «Друк етикетки»)
      if (code) { this.barcode = code; await this.scan(); }
      this.tab = 'collected';
    },
    editSample (s) { this.editing = s; this.sampleEditOpen = true; },
    askDelete (s) { this.editing = s; this.deleteOpen = true; },
    async doDelete () {
      try { await this.$api.deleteSample(this.editing.barcode); this.notifyOk(_tr('Пробу видалено')); this.afterChange(); } catch (e) { this.notifyError(e); }
    },
    afterChange () {
      this.loadLists();
      if (this.scanned) this.scan();
    },
    onCreated (order) {
      this.loadLists();
      const first = order && order.samples && order.samples[0];
      if (first) { this.barcode = first.barcode; this.scan(); }
    }
  }
};
</script>
