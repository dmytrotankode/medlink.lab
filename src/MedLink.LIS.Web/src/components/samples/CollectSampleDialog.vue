<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 560px; max-width: 96vw" data-testid="collectDialog">
      <q-card-section class="row items-center bg-teal-6 text-white q-py-sm">
        <q-icon name="colorize" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Забір біоматеріалу') }}</div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section v-if="sample">
        <div class="row q-col-gutter-md">
          <div class="col-12 col-sm-6">
            <div class="text-caption text-grey-7">{{ $tr('Пробірка') }}</div>
            <div class="row items-center no-wrap q-gutter-sm">
              <div :style="{ background: tubeColor, width: '16px', height: '26px', borderRadius: '3px 3px 8px 8px', border: '1px solid #999' }" />
              <div>
                <div class="text-weight-bold">{{ tubeName }}</div>
                <div class="text-caption">{{ biomaterialName }}</div>
              </div>
            </div>
            <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Штрихкод') }}</div>
            <div class="mono text-h6">{{ sample.barcode }}</div>
            <div v-if="patientName" class="text-caption text-grey-7 q-mt-sm">{{ $tr('Пацієнт') }}</div>
            <div v-if="patientName" class="text-weight-bold">{{ patientName }}</div>
            <div v-if="tubeMeta" class="text-caption text-grey-7 q-mt-sm">{{ tubeMeta }}</div>
          </div>
          <div class="col-12 col-sm-6">
            <div class="section-title">{{ $tr('Чек-лист') }}</div>
            <q-list dense>
              <q-item tag="label" v-ripple>
                <q-item-section avatar><q-checkbox v-model="checklist.idVerified" color="teal-6" data-testid="chk-id" /></q-item-section>
                <q-item-section><q-item-label>{{ $tr('Особу пацієнта перевірено') }}</q-item-label><q-item-label caption>{{ $tr('ПІБ + дата народження') }}</q-item-label></q-item-section>
              </q-item>
              <div class="row q-col-gutter-sm q-px-sm q-pb-sm" data-testid="collectIdentification">
                <div class="col-12"><q-select v-model="idMethod" :options="idMethods" emit-value map-options outlined dense :label="$tr('Другий ідентифікатор') + (idRequired ? ' *' : '')" :hint="idRequired ? $tr('Обов\'язково в цій лабораторії: звіряється з карткою пацієнта') : $tr('За потреби: звіряється з карткою пацієнта')" data-testid="collectIdMethod" /></div>
                <div v-if="idMethod === 'NAME_DOB'" class="col-12 col-sm-6"><q-input v-model="idBirthDate" type="date" outlined dense :label="$tr('Дата народження зі слів / документа *')" data-testid="collectIdBirthDate" /></div>
                <template v-if="idMethod === 'NAME_DOCUMENT'">
                  <div class="col-12 col-sm-5"><q-input v-model="idDocType" outlined dense :label="$tr('Тип документа *')" :hint="$tr('Паспорт, ID-картка, свідоцтво')" data-testid="collectIdDocType" /></div>
                  <div class="col-12 col-sm-7"><q-input v-model="idDocNumber" outlined dense :label="$tr('Номер документа *')" data-testid="collectIdDocNumber" /></div>
                </template>
              </div>
              <q-item tag="label" v-ripple>
                <q-item-section avatar><q-checkbox v-model="checklist.fasting" color="teal-6" data-testid="chk-fasting" /></q-item-section>
                <q-item-section><q-item-label>{{ $tr('Умови підготовки дотримано') }}</q-item-label><q-item-label caption>{{ $tr('натще / режим прийому ліків') }}</q-item-label></q-item-section>
              </q-item>
              <q-item tag="label" v-ripple>
                <q-item-section avatar><q-checkbox v-model="checklist.orderOfDraw" color="teal-6" data-testid="chk-order" /></q-item-section>
                <q-item-section><q-item-label>{{ $tr('Порядок забору пробірок') }}</q-item-label><q-item-label caption>{{ $tr('за встановленою черговістю забору') }}</q-item-label></q-item-section>
              </q-item>
              <q-item tag="label" v-ripple>
                <q-item-section avatar><q-checkbox v-model="checklist.mixing" color="teal-6" data-testid="chk-mixing" /></q-item-section>
                <q-item-section><q-item-label>{{ $tr('Перемішано') }}</q-item-label><q-item-label caption>{{ inversions ? $tr('{0} інверсій', [inversions]) : $tr('інверсії за інструкцією') }}</q-item-label></q-item-section>
              </q-item>
            </q-list>
            <div class="row q-col-gutter-sm q-mt-xs">
              <div class="col-6"><q-input v-model="volumeMl" type="number" step="0.1" outlined dense :label="$tr('Об’єм, мл')" data-testid="collectVolume" /></div>
              <div class="col-6"><q-input v-model="collectTime" type="time" outlined dense :label="$tr('Час забору')" :error="timeInFuture" :error-message="$tr('Час забору не може бути пізніше поточного')" hide-bottom-space data-testid="collectTime" /></div>
            </div>
            <q-input data-guide-id="collect-roll-barcode-input" v-if="rollMode" v-model="externalBarcode" outlined dense clearable class="q-mt-sm" :label="rollRequired ? $tr('Рулонний штрихкод пробірки (обов’язково)') : $tr('Рулонний штрихкод пробірки')" :hint="$tr('Відскануйте готову наклейку з рулону')" data-testid="collectRollBarcode" />
          </div>
        </div>
        <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <span v-if="!canConfirm && !saving" class="text-caption text-grey-7 q-mr-sm">{{ confirmHint }}</span>
        <q-btn color="teal-6" icon="check" :label="$tr('Підтвердити забір')" :loading="saving" :disable="!canConfirm" data-testid="collectConfirm" @click="confirm" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { parseDecimal, formatTime } from '../../utils/format';

export default {
  name: 'CollectSampleDialog',
  props: {
    value: Boolean,
    sample: { type: Object, default: null },
    patientName: { type: String, default: '' }
  },
  data () {
    return {
      checklist: { idVerified: false, fasting: false, orderOfDraw: false, mixing: false },
      idMethod: null, idBirthDate: '', idDocType: '', idDocNumber: '',
      idMethods: [{ label: _tr('Не вказано'), value: null }, { label: _tr('ПІБ + дата народження'), value: 'NAME_DOB' }, { label: _tr('ПІБ + документ'), value: 'NAME_DOCUMENT' }],
      volumeMl: null,
      collectTime: '',
      externalBarcode: '',
      saving: false,
      error: ''
    };
  },
  computed: {
    tube () {
      if (!this.sample) return null;
      if (this.sample.tube && typeof this.sample.tube === 'object') return this.sample.tube;
      return this.$store.getters['dictionaries/byId']('tube-types', this.sample.tubeTypeId);
    },
    biomaterial () {
      if (!this.sample) return null;
      if (this.sample.biomaterial && typeof this.sample.biomaterial === 'object') return this.sample.biomaterial;
      return this.$store.getters['dictionaries/byId']('biomaterials', this.sample.biomaterialTypeId);
    },
    tubeName () { return (this.tube && this.tube.name) || this.sample.tubeName || _tr('Пробірка'); },
    tubeColor () { return (this.tube && this.tube.colorCode) || '#bbb'; },
    biomaterialName () { return (this.biomaterial && this.biomaterial.name) || this.sample.biomaterialName || ''; },
    inversions () { return this.tube && this.tube.inversionsCount; },
    tubeMeta () {
      if (!this.tube) return '';
      return [this.tube.anticoagulant ? _tr('антикоагулянт: {0}', [this.tube.anticoagulant]) : null, this.tube.volumeMl ? _tr('{0} мл', [this.tube.volumeMl]) : null, this.tube.orderOfDrawIndex ? _tr('порядок забору #{0}', [this.tube.orderOfDrawIndex]) : null].filter(Boolean).join(' · ');
    },
    rollMode () { const m = this.$store.getters['context/modules']; return !!(m && m.preanalytics); },
    rollRequired () { return this.rollMode && !!(this.$store.state.context.labSettings || {}).preprintedBarcodes && !(this.sample && this.sample.externalBarcode); },
    allChecked () { return Object.values(this.checklist).every(Boolean); },
    idRequired () { return !!(this.$store.state.context.labSettings || {}).requireTwoPatientIdentifiers; },
    /** Момент забору: сьогоднішня дата і час з поля (медсестра може підтвердити забір трохи пізніше, ніж узяла кров). */
    collectedAt () {
      const m = /^(\d{1,2}):(\d{2})$/.exec(this.collectTime || '');
      if (!m) return null;
      const d = new Date(); d.setHours(Number(m[1]), Number(m[2]), 0, 0);
      if (d.getTime() - Date.now() > 12 * 3600000) d.setDate(d.getDate() - 1); // забір до півночі, підтверджений після
      return d;
    },
    timeInFuture () { return !!this.collectedAt && this.collectedAt.getTime() - Date.now() > 60000; },
    canConfirm () { return this.allChecked && !this.timeInFuture && (!this.rollRequired || !!(this.externalBarcode || '').trim()); },
    confirmHint () {
      if (!this.allChecked) return _tr('Позначте всі пункти чек-листа');
      if (this.timeInFuture) return '';
      return _tr('Відскануйте рулонний штрихкод');
    }
  },
  watch: {
    value (v) {
      if (v) {
        this.checklist = { idVerified: false, fasting: false, orderOfDraw: false, mixing: false };
        this.idMethod = this.idRequired ? 'NAME_DOB' : null; this.idBirthDate = ''; this.idDocType = ''; this.idDocNumber = '';
        this.volumeMl = null;
        this.collectTime = formatTime(new Date());
        this.externalBarcode = '';
        this.error = '';
        this.$store.dispatch('dictionaries/loadMany', ['tube-types', 'biomaterials']);
      }
    }
  },
  methods: {
    /** Другий ідентифікатор пацієнта (FR-GAP-002): сервер звіряє його з карткою і зберігає спосіб у пробі. */
    identification () {
      if (!this.idMethod) return {};
      return this.idMethod === 'NAME_DOB'
        ? { idMethod: this.idMethod, birthDate: this.idBirthDate || null }
        : { idMethod: this.idMethod, documentType: (this.idDocType || '').trim() || null, documentNumber: (this.idDocNumber || '').trim() || null };
    },
    async confirm () {
      this.saving = true;
      this.error = '';
      try {
        const res = await this.$api.collectSample(this.sample.barcode, { checklist: { ...this.checklist, ...this.identification() }, volumeMl: parseDecimal(this.volumeMl), collectedAt: this.collectedAt ? this.collectedAt.toISOString() : undefined, externalBarcode: this.rollMode ? ((this.externalBarcode || '').trim() || undefined) : undefined });
        this.$q.notify({ type: 'positive', message: _tr('Пробу {0} забрано', [this.sample.barcode]) });
        this.$emit('collected', res || this.sample);
        this.$emit('input', false);
      } catch (e) {
        this.error = e.userMessage || _tr('Не вдалося зафіксувати забір');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>
