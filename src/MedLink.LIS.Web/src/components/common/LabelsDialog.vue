<template>
  <q-dialog :value="value" :persistent="batch" @input="$emit('input', $event)">
    <q-card style="min-width: 720px; max-width: 95vw" data-testid="labelsDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="print" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Етикетки пробірок') }}<span v-if="batch && labels.length" class="q-ml-sm text-weight-regular" data-testid="labelsCount">{{ labels.length }}</span></div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section :style="batch ? 'max-height: 62vh; overflow: auto' : ''">
        <div v-if="loading" class="text-center q-pa-lg"><q-spinner color="primary" size="36px" /></div>
        <empty-state v-else-if="!labels.length" :title="$tr('Етикеток немає')" :hint="$tr('API не повернуло етикетки для цього замовлення')" icon="label_off" />
        <div v-else class="row q-col-gutter-md" data-testid="labelsGrid">
          <div v-for="l in labels" :key="l.barcode" :class="batch ? 'col-12 col-sm-6 col-md-4' : 'col-12 col-md-6'" :data-testid="`label-${l.barcode}`">
            <label-sticker :label="l" />
            <div class="row items-center justify-center q-gutter-sm q-mt-xs">
              <q-btn dense flat size="sm" color="primary" icon="print" :label="$tr('Друк етикетки')" :disable="!l.zpl" @click="printLabelsViaAgent([l])" />
              <q-btn dense flat size="sm" color="primary" icon="picture_as_pdf" label="PDF" @click="downloadSinglePdf(l.barcode)" />
              <q-btn dense flat size="sm" color="grey-8" icon="code" :disable="!l.zpl" @click="showZpl = showZpl === l.barcode ? null : l.barcode" />
            </div>
            <pre v-if="showZpl === l.barcode" class="mono q-pa-sm bg-grey-2" style="font-size: 11px; white-space: pre-wrap; border-radius: 4px">{{ l.zpl }}</pre>
          </div>
        </div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Закрити')" data-testid="labelsClose" @click="close" />
        <q-btn-dropdown outline color="primary" icon="picture_as_pdf" :label="$tr('PDF етикетки')" :disable="!labels.length">
          <q-list dense>
            <q-item clickable v-close-popup @click="downloadPdf('30x20')">
              <q-item-section avatar><q-icon name="label" size="xs" /></q-item-section>
              <q-item-section><q-item-label>{{ $tr('30×20 мм') }}</q-item-label><q-item-label caption>{{ $tr('термоетикетка') }}</q-item-label></q-item-section>
            </q-item>
            <q-item clickable v-close-popup @click="downloadPdf('50x25')">
              <q-item-section avatar><q-icon name="label" size="xs" /></q-item-section>
              <q-item-section><q-item-label>{{ $tr('50×25 мм') }}</q-item-label><q-item-label caption>{{ $tr('розширена етикетка') }}</q-item-label></q-item-section>
            </q-item>
            <q-item clickable v-close-popup @click="downloadPdf('a4')">
              <q-item-section avatar><q-icon name="grid_view" size="xs" /></q-item-section>
              <q-item-section><q-item-label>{{ $tr('Аркуш A4') }}</q-item-label><q-item-label caption>{{ $tr('сітка етикеток') }}</q-item-label></q-item-section>
            </q-item>
          </q-list>
        </q-btn-dropdown>
        <q-btn data-guide-id="orders-lbl-svg" outline color="primary" icon="print" :label="$tr('Друк SVG (браузер)')" :disable="!labels.length" @click="printSvg" />
        <q-btn color="primary" icon="print" :label="batch ? $tr('Друкувати') : $tr('Друк усіх етикеток')" :disable="!labels.length" data-testid="printAllLabels" data-guide-id="labels-print-all" @click="printAll" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import LabelSticker from './LabelSticker.vue';
import labelPrintMixin from '../../mixins/labelPrintMixin';
import { copyToClipboard } from '../../utils/format';
import { printLabelsSvg } from '../../services/printAgentService';

export default {
  name: 'LabelsDialog',
  mixins: [labelPrintMixin],
  components: { LabelSticker },
  props: {
    value: Boolean,
    labels: { type: Array, default: () => [] },
    loading: { type: Boolean, default: false },
    orderId: { type: String, default: null },
    /** Пачка етикеток (масове надходження): діалог не закривається Escape, після успішного друку закривається сам. */
    batch: { type: Boolean, default: false }
  },
  data () {
    return { showZpl: null };
  },
  methods: {
    copyZpl (l) {
      copyToClipboard(l.zpl).then(() => this.$q.notify({ type: 'positive', message: _tr('ZPL для {0} скопійовано', [l.barcode]) }));
    },
    printSvg () { printLabelsSvg(this.labels); },
    close () { this.$emit('input', false); this.$emit('closed'); },
    async printAll () {
      const ok = await this.printLabelsViaAgent(this.labels);
      if (ok) { this.$emit('printed'); if (this.batch) this.close(); }
    },
    downloadPdf (size) {
      if (this.orderId) {
        this.$openApiFile(this.$api.orderLabelsPdfUrl(this.orderId, size));
      } else if (this.labels.length) {
        this.$openApiFile(this.$api.sampleLabelPdfUrl(this.labels[0].barcode, size));
      }
    },
    downloadSinglePdf (barcode) {
      this.$openApiFile(this.$api.sampleLabelPdfUrl(barcode, '30x20'));
    }
  }
};
</script>
