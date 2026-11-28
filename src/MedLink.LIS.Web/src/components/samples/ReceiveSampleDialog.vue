<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 520px; max-width: 96vw" data-testid="receiveDialog">
      <q-card-section class="row items-center bg-cyan-7 text-white q-py-sm">
        <q-icon name="inbox" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Прийом проб у лабораторії (бракераж)') }}</div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section>
        <div class="text-caption text-grey-7 q-mb-xs">{{ $tr('Проби до прийому') }}</div>
        <q-list dense bordered separator class="q-mb-sm">
          <q-item v-for="s in samples" :key="s.barcode" tag="label">
            <q-item-section avatar><q-checkbox v-model="selected" :val="s.barcode" color="cyan-7" /></q-item-section>
            <q-item-section>
              <q-item-label class="mono text-weight-bold">{{ s.barcode }}</q-item-label>
              <q-item-label caption>{{ s.tubeName || (s.tube && s.tube.name) || '' }} · <status-chip :value="s.status" type="sample" dense /></q-item-label>
            </q-item-section>
          </q-item>
        </q-list>
        <div class="section-title">{{ $tr('Візуальна оцінка якості') }}</div>
        <div class="row q-gutter-sm">
          <q-checkbox data-guide-id="order-rcv-hemolysis" v-model="flags.isHemolyzed" :label="$tr('Гемоліз')" color="negative" />
          <q-checkbox v-model="flags.isLipemic" :label="$tr('Ліпемія')" color="warning" />
          <q-checkbox v-model="flags.isIcteric" :label="$tr('Іктеричність')" color="warning" />
          <q-checkbox v-model="flags.isClotted" :label="$tr('Згусток')" color="negative" />
          <q-checkbox v-model="flags.isInsufficientVolume" :label="$tr('Недостатній об’єм')" color="negative" />
        </div>
        <div class="section-title q-mt-sm">{{ $tr('Холодовий ланцюг') }}</div>
        <div class="row q-col-gutter-sm items-start">
          <q-input v-model="temperatureC" type="number" step="0.1" dense outlined :label="$tr('Температура прийому, °C')" class="col-12 col-sm-5" data-testid="receiveTemperature" />
          <q-checkbox v-model="flags.isColdChainViolated" :label="$tr('Порушення холодового ланцюга')" color="light-blue-8" class="col-12 col-sm-7" data-testid="receiveColdChain" />
          <q-input v-if="flags.isColdChainViolated" v-model="coldChainNote" dense outlined autogrow maxlength="256" class="col-12" :label="$tr('Пояснення (обов’язково)')"
            :rules="[v => !!(v && v.trim()) || $tr('Опишіть порушення')]" data-testid="receiveColdChainNote" />
        </div>
        <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="cyan-7" icon="check" :label="$tr('Прийняти')" :loading="saving" :disable="!selected.length || coldChainNoteMissing" data-testid="receiveConfirm" @click="confirm" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
export default {
  name: 'ReceiveSampleDialog',
  props: {
    value: Boolean,
    samples: { type: Array, default: () => [] }
  },
  data () {
    return {
      selected: [],
      flags: { isHemolyzed: false, isLipemic: false, isIcteric: false, isClotted: false, isInsufficientVolume: false, isColdChainViolated: false },
      temperatureC: null,
      coldChainNote: '',
      saving: false,
      error: ''
    };
  },
  computed: {
    coldChainNoteMissing () { return this.flags.isColdChainViolated && !(this.coldChainNote || '').trim(); }
  },
  watch: {
    value (v) {
      if (v) {
        this.selected = this.samples.filter(s => ['COLLECTED', 'IN_TRANSIT', 'PENDING'].includes(s.status)).map(s => s.barcode);
        this.flags = { isHemolyzed: false, isLipemic: false, isIcteric: false, isClotted: false, isInsufficientVolume: false, isColdChainViolated: false };
        this.temperatureC = null;
        this.coldChainNote = '';
        this.error = '';
      }
    }
  },
  methods: {
    payload () {
      const t = this.temperatureC === null || this.temperatureC === '' ? null : Number(this.temperatureC);
      return {
        ...this.flags,
        temperatureC: Number.isFinite(t) ? t : null,
        coldChainNote: this.flags.isColdChainViolated ? this.coldChainNote.trim() : null
      };
    },
    async confirm () {
      this.saving = true;
      this.error = '';
      const failed = [];
      for (const barcode of this.selected) {
        try {
          await this.$api.receiveSample(barcode, this.payload());
        } catch (e) {
          failed.push(`${barcode}: ${e.userMessage || 'помилка'}`);
        }
      }
      this.saving = false;
      if (failed.length) {
        this.error = failed.join('; ');
        if (failed.length < this.selected.length) this.$emit('received');
        return;
      }
      this.$q.notify({ type: 'positive', message: _tr('Прийнято проб: {0}', [this.selected.length]) });
      this.$emit('received');
      this.$emit('input', false);
    }
  }
};
</script>
