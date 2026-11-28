<template>
  <div class="medlink-card q-pa-md" data-testid="misEmulator">
    <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Імітація передачі направлення з МІС: оберіть послуги та показники й надішліть направлення в ЛІС. Інструмент для перевірки, доступний адміністратору.') }}</div>
    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-4"><patient-select v-model="em.patient" :allow-create="false" /></div>
      <div class="col-6 col-md-2"><q-select data-guide-id="refs-em-context" v-model="em.context" dense outlined emit-value map-options :options="[{ label: $tr('Стаціонар'), value: 'INPATIENT' }, { label: $tr('Амбулаторія'), value: 'AMBULATORY' }]" :label="$tr('Контур')" /></div>
      <div class="col-6 col-md-2"><q-select data-guide-id="refs-source" v-model="em.source" dense outlined emit-value map-options clearable :options="sourceOptions" :label="$tr('Джерело')" /></div>
      <div class="col-6 col-md-2"><q-input data-guide-id="refs-em-dep" v-model="em.department" dense outlined :label="$tr('Відділення')" /></div>
      <div class="col-3 col-md-1"><q-input data-guide-id="refs-em-ward" v-model="em.ward" dense outlined :label="$tr('Палата')" /></div>
      <div class="col-3 col-md-1"><q-input data-guide-id="refs-em-bed" v-model="em.bed" dense outlined :label="$tr('Ліжко')" /></div>
      <div class="col-6 col-md-3"><q-input data-guide-id="refs-em-doctor" v-model="em.doctorName" dense outlined :label="$tr('Лікар')" /></div>
      <div class="col-6 col-md-3"><q-input data-guide-id="refs-em-ehnum" v-model="em.ehealthReferralNumber" dense outlined :label="$tr('№ е-направлення (зовнішній контур)')" :hint="$tr('Заповнюйте, лише якщо направлення створено в ЄСОЗ')" /></div>
      <div class="col-6 col-md-3"><q-select data-guide-id="refs-em-package" v-model="em.package" dense outlined clearable :options="packages" option-label="name" :label="$tr('Пакет послуг')" @input="applyPackage" /></div>
      <div class="col-6 col-md-3 row items-center"><q-toggle data-guide-id="refs-em-cito" v-model="em.cito" :label="$tr('Терміново')" color="deep-orange-6" /></div>
    </div>
    <q-separator class="q-my-sm" />
    <div class="row q-col-gutter-sm">
      <div v-for="svc in catalog" :key="svc.interventionCode" class="col-12 col-md-6 col-lg-4">
        <q-card flat bordered :class="em.selected[svc.interventionCode] ? 'bg-blue-1' : ''">
          <q-card-section class="q-pa-sm">
            <q-checkbox :value="!!em.selected[svc.interventionCode]" dense @input="toggleService(svc, $event)">
              <b>{{ svc.name }}</b>&nbsp;<span class="text-caption text-grey-7">{{ svc.interventionCode }}</span>
            </q-checkbox>
            <q-badge class="q-ml-xs" :color="readinessColor(svc.readiness)" :label="readinessLabel(svc.readiness)" />
            <div v-if="em.selected[svc.interventionCode] && svc.mode !== 'FIXED'" class="q-mt-xs">
              <q-checkbox v-for="i in svc.indicators" :key="i.code" v-model="em.selected[svc.interventionCode]" :val="i.code" dense class="q-mr-sm" :disable="i.isRequired && svc.mode === 'SELECTABLE'">
                <span :class="i.performedInHouse ? '' : 'text-negative'">{{ i.name || i.code }}<q-tooltip>{{ i.code }}{{ i.performedInHouse ? '' : (' ' + $tr('— немає приладу')) }}</q-tooltip></span>
              </q-checkbox>
            </div>
            <div v-else-if="svc.mode === 'FIXED'" class="text-caption text-grey-7">Фіксований склад: {{ svc.indicators.map(i => i.name || i.code).join(', ') }}</div>
          </q-card-section>
        </q-card>
      </div>
    </div>
    <div class="row justify-end q-mt-sm">
      <div v-if="!em.patient || !Object.keys(em.selected).length" class="text-caption text-grey-7 self-center q-mr-sm">{{ $tr('Оберіть пацієнта та хоча б одну послугу') }}</div>
      <q-btn unelevated color="primary" icon="send" :label="$tr('Надіслати направлення в ЛІС')" :disable="!em.patient || !Object.keys(em.selected).length" data-testid="sendMisReferral" @click="sendReferral" />
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import PatientSelect from '../common/PatientSelect.vue';

const READINESS = { READY: [_tr('Прилад є'), 'positive'], PARTIAL: [_tr('Прилад є частково'), 'orange-7'], NO_EQUIPMENT: [_tr('Немає приладу'), 'negative'], UNMAPPED: [_tr('Не співставлено'), 'grey-6'] };

export default {
  name: 'MisEmulatorPanel',
  components: { PatientSelect },
  mixins: [apiMixin],
  data () {
    return {
      catalog: [], packages: [],
      em: { patient: null, context: 'INPATIENT', source: null, department: _tr('Хірургічне відділення'), ward: '', bed: '', doctorName: _tr('Лікар МІС'), ehealthReferralNumber: '', package: null, cito: false, selected: {} },
      sourceOptions: [{ label: _tr('Стаціонар'), value: 'INPATIENT' }, { label: _tr('Поліклініка'), value: 'POLYCLINIC' }, { label: _tr('Е-направлення ЄСОЗ'), value: 'EHEALTH' }, { label: _tr('Партнер'), value: 'PARTNER' }]
    };
  },
  created () { this.loadCatalog(); },
  methods: {
    readinessLabel (s) { return (READINESS[s] || [s])[0]; },
    readinessColor (s) { return (READINESS[s] || [s, 'grey-6'])[1]; },
    async loadCatalog () {
      await this.callApi(async () => {
        const [c, p] = await Promise.all([this.$api.misCatalog(), this.$api.misPackages()]);
        this.catalog = c.services.filter(s => !s.isPathology); this.packages = p;
      });
    },
    toggleService (svc, on) {
      const sel = { ...this.em.selected };
      if (on) sel[svc.interventionCode] = svc.indicators.filter(i => i.isDefault || i.isRequired).map(i => i.code);
      else delete sel[svc.interventionCode];
      this.em.selected = sel;
    },
    applyPackage (p) {
      if (!p) return;
      const sel = {};
      (p.items || []).forEach(i => { sel[i.serviceCode] = i.indicators || []; });
      this.em.selected = sel; this.em.cito = !!p.isCito;
      if (p.context && p.context !== 'ANY') this.em.context = p.context;
    },
    async sendReferral () {
      const e = this.em;
      const body = {
        misReferralId: this.uuid(), referralNumber: _tr('НП-{0}', [Date.now().toString().slice(-6)]), context: e.context, source: e.source, patientId: e.patient.id,
        department: e.department, ward: e.ward || null, bed: e.bed || null, doctorName: e.doctorName, doctorId: this.$store.state.context.employeeId || null,
        priority: e.cito ? 'CITO' : 'ROUTINE', ehealthReferralNumber: e.ehealthReferralNumber || null,
        package: e.package ? { code: e.package.code, name: e.package.name, cito: e.package.isCito } : null,
        items: Object.keys(e.selected).map(code => ({ interventionCode: code, indicators: e.selected[code] }))
      };
      const r = await this.callApi(() => this.$api.createMisReferral(body), { success: _tr('Направлення прийнято ЛІС') });
      if (r) {
        (r.warnings || []).forEach(w => this.$q.notify({ type: 'warning', message: w, timeout: 6000 }));
        this.em.selected = {}; this.em.package = null;
        this.$router.push({ name: 'lab-incoming-referrals', query: { order: r.orderId } });
      }
    },
    uuid () {
      if (window.crypto && window.crypto.randomUUID) return window.crypto.randomUUID();
      return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, c => { const r = Math.random() * 16 | 0; return (c === 'x' ? r : (r & 0x3 | 0x8)).toString(16); });
    }
  }
};
</script>
