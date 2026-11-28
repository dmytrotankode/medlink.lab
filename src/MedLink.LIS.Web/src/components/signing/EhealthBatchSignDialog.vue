<template>
  <div>
    <batch-signing-key-dialog :visible-dialog="visibleDialog && !signingData" @keyReady="onSigningKeyReady" @closeDialog="onCloseDialog" />

    <q-dialog id="dialog" persistent :value="visibleDialog && signingData" @input="onBatchDialogVisibilityChange">
      <q-card style="min-width: 700px; min-height: 570px;" data-testid="ehealthBatchSignDialog">
        <q-toolbar>
          <q-avatar><q-icon name="fas fa-key" /></q-avatar>
          <q-toolbar-title>{{ $tr('Пакетний підпис діагностичних звітів') }}</q-toolbar-title>
          <q-btn flat round dense icon="close" data-testid="ehealthBatchSignClose" @click="onCloseDialog" />
        </q-toolbar>
        <q-card-section style="min-height: 450px;">
          <div style="max-height: 450px" class="scroll">
            <q-table hide-bottom dense flat :columns="columns" :data="rows" row-key="orderId" :pagination="{ rowsPerPage: 0 }" data-testid="ehealthBatchSignTable">
              <template v-slot:body-cell-status="props">
                <q-td :props="props" :data-testid="`ehealthBatchSignStatus-${props.row.orderId}`">
                  <q-spinner-dots v-if="props.row.loading" color="primary" size="2em" />
                  <div v-else-if="props.row.error">
                    <span>{{ $tr('Помилка') }}</span>
                    <q-btn dense round flat icon="error" color="primary">
                      <q-popup-proxy><div class="q-pa-sm" :data-testid="`ehealthBatchSignError-${props.row.orderId}`">{{ props.row.error }}</div></q-popup-proxy>
                    </q-btn>
                  </div>
                  <span v-else>{{ props.row.statusCaption }}</span>
                </q-td>
              </template>
            </q-table>
          </div>
          <div v-if="signingProgress" class="text-center q-mb-xs" data-testid="ehealthBatchSignProgress">
            <q-chip v-if="!isAllProcessed">
              <span class="q-mr-md">{{ $tr('Відбувається процес підпису діагностичних звітів, зачекайте ({0})', [signingProgress]) }}</span>
              <q-spinner-dots color="primary" size="2em" />
            </q-chip>
            <q-chip v-else>
              <span class="q-mr-md">{{ $tr('Оброблено діагностичних звітів ({0})', [signingProgress]) }}</span>
            </q-chip>
          </div>
        </q-card-section>
        <q-card-actions class="absolute-bottom-right q-pb-md">
          <q-btn v-if="signMethod !== mockMethod" :disable="disableButtonSigningData" flat color="primary" :label="$tr('Змінити ключ')" class="q-ml-sm" data-testid="ehealthBatchSignChangeKey" @click="onPreviousStep" />
          <q-btn :disable="disableButtonSigningData" color="primary" :label="$tr('Підписати')" data-testid="ehealthBatchSignStart" @click="onStartSigning" />
        </q-card-actions>

        <q-dialog v-model="closeDialog" persistent>
          <q-card style="width: 400px;" data-testid="ehealthBatchSignCloseConfirm">
            <q-card-section class="row items-center q-pb-none">
              <span class="q-ml-sm q-mt-md">{{ $tr('Ви впевнені, що хочете закрити пакетний підпис діагностичних звітів? Підпис буде призупинено!') }}</span>
            </q-card-section>
            <q-card-actions align="right">
              <q-btn flat :label="$tr('Ні')" color="negative" data-testid="ehealthBatchSignCloseNo" @click="onNoCloseDialog" />
              <q-btn glossy unelevated color="primary" :label="$tr('Так')" data-testid="ehealthBatchSignCloseYes" @click="onYesCloseDialog" />
            </q-card-actions>
          </q-card>
        </q-dialog>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import BatchSigningKeyDialog from './BatchSigningKeyDialog.vue';
import { describeApiError } from '../../services/http';
import { signGlobalWidget } from '../../services/signing/global-sign-widget';
import { signBatchData, packageBytes, signerOf } from '../../services/signing/batch-sign-data';
import { BATCH_SIGN_METHOD } from '../../services/signing/batch-sign-methods';

export default {
  name: 'EhealthBatchSignDialog',
  components: { BatchSigningKeyDialog },
  props: {
    visibleDialog: { type: Boolean, default: false },
    selectedItems: { type: Array, required: true },
    simulated: { type: Boolean, default: false }
  },
  data () {
    return {
      rows: [],
      columns: [
        { name: 'order', field: 'orderNumber', label: _tr('Направлення в лабораторії'), align: 'left' },
        { name: 'patient', field: 'patientName', label: _tr('Пацієнт'), align: 'left' },
        { name: 'status', field: 'statusCaption', label: _tr('Статус'), align: 'center' }
      ],
      signingData: false,
      disableButtonSigningData: false,
      signMethod: null,
      certificate: null,
      frame: null,
      stop: false,
      started: false,
      closeDialog: false,
      mockMethod: BATCH_SIGN_METHOD.MOCK
    };
  },
  computed: {
    processed () { return this.rows.filter(r => r.loading === false); },
    notProcessed () { return this.rows.filter(r => r.loading === true); },
    signingProgress () {
      if (!this.processed.length && !this.notProcessed.length) return '';
      return `${this.processed.length}/${this.notProcessed.length + this.processed.length}`;
    },
    isAllProcessed () { return !this.notProcessed.length && this.processed.length > 0; }
  },
  watch: {
    visibleDialog: { immediate: true, handler (value) { if (value) this.reset(); } }
  },
  methods: {
    reset () {
      this.rows = this.selectedItems.map(i => ({ orderId: i.orderId, orderNumber: i.orderNumber, patientName: i.patientName, statusCaption: i.ehealthLabel, loading: undefined, error: null }));
      this.frame = null;
      this.certificate = null;
      this.stop = false;
      this.started = false;
      this.disableButtonSigningData = false;
      this.signMethod = this.simulated ? BATCH_SIGN_METHOD.MOCK : null;
      this.signingData = this.simulated;
    },
    onSigningKeyReady ({ method, certificate }) {
      this.signMethod = method;
      this.certificate = certificate || null;
      if (method === BATCH_SIGN_METHOD.WIDGET) {
        this.frame = signGlobalWidget.signWidget();
        signGlobalWidget.disappearingSignWidgetFrame(false);
      }
      this.signingData = true;
    },
    onBatchDialogVisibilityChange (isVisible) {
      if (!isVisible) this.onCloseDialog();
    },
    onCloseDialog () {
      if (this.isAllProcessed || !this.started) {
        this.resetSigningState();
        this.$emit('batchDialogClose', this.started);
        return;
      }
      this.closeDialog = true;
    },
    onNoCloseDialog () { this.closeDialog = false; },
    onYesCloseDialog () {
      this.stop = true;
      this.closeDialog = false;
      this.resetSigningState();
      this.$emit('batchDialogClose', this.started);
    },
    resetSigningState () {
      signGlobalWidget.disappearingSignWidgetFrame(true);
      this.frame = null;
      this.certificate = null;
      this.signMethod = this.simulated ? BATCH_SIGN_METHOD.MOCK : null;
      this.signingData = this.simulated;
    },
    onPreviousStep () { this.resetSigningState(); },
    setRow (orderId, patch) {
      this.rows = this.rows.map(r => (r.orderId === orderId ? { ...r, ...patch } : r));
    },
    async onStartSigning () {
      this.disableButtonSigningData = true;
      this.started = true;
      this.rows = this.rows.map(r => ({ ...r, loading: true, error: null }));
      const method = this.signMethod;
      const certificate = this.certificate;
      const frame = this.frame;
      for (const row of [...this.rows]) {
        if (this.stop) break;
        try {
          await this.signOne(row.orderId, method, certificate, frame);
          this.setRow(row.orderId, { loading: false, statusCaption: _tr('Поставлено в чергу відправки') });
        } catch (e) {
          this.setRow(row.orderId, { loading: false, error: this.errorText(e) });
        }
      }
    },
    errorText (e) {
      if (e && e.apiStatus !== undefined) return describeApiError(e).message;
      if (e && e.message) return e.message;
      if (e && typeof e.GetMessage === 'function') return e.GetMessage();
      return String(e);
    },
    async signOne (orderId, method, certificate, frame) {
      const prepared = (await this.$api.ehealthSignQueuePrepare([orderId])).results[0];
      if (!prepared.ok) throw new Error(prepared.error);
      let signedData;
      let signer;
      if (method === BATCH_SIGN_METHOD.MOCK) {
        const r = await this.$api.ehealthMockSign(orderId, { kind: 'submit' });
        signedData = r.signedData;
        signer = r.signer;
      } else {
        signedData = await signBatchData({ method, dataToSign: packageBytes(prepared.prepared.submission.package), frame });
        signer = signerOf(certificate);
      }
      if (!signedData) throw new Error(_tr('Помилка під час підписання'));
      const submitted = (await this.$api.ehealthSignQueueSubmit([{ orderId, signedData, signer }])).results[0];
      if (!submitted.ok) throw new Error(submitted.error);
    }
  }
};
</script>
