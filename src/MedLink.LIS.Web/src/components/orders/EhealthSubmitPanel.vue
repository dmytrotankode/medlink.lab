<template>
  <div class="medlink-card q-mb-md" data-testid="ehealthPanel">
    <div class="medlink-card__title">
      <span><q-icon name="cloud_upload" class="q-mr-xs" />{{ $tr('ЄСОЗ: діагностичний звіт') }}</span>
      <q-badge :color="color" :label="info.label || '—'" data-testid="ehealthPanelStatus" />
    </div>
    <div class="q-pa-sm">
      <div v-if="info.problems && info.problems.length" class="text-caption text-grey-7 q-mb-sm" data-testid="ehealthPanelProblems">{{ $tr('Відправка недоступна: {0}', [info.problems.join('; ')]) }}</div>
      <div class="row q-gutter-sm">
        <q-btn data-guide-id="orders-esoz-conclusion" v-if="can('OrderConclusionRead')" outline dense color="primary" icon="edit_note" :label="$tr('Висновок звіту')" data-testid="ehealthConclusion" @click="conclusionOpen = true" />
        <q-btn v-if="info.canSubmit && can('EhealthReportSubmit') && can('EhealthReportPrepare')" unelevated dense color="primary" icon="draw" :label="$tr('Підписати КЕП і відправити')" :loading="busy" data-testid="ehealthSubmit" @click="submit" />
        <q-btn v-if="info.canRetry && can('EhealthReportRetry')" outline dense color="primary" icon="replay" :label="$tr('Повторити відправку')" :loading="busy" data-testid="ehealthRetry" @click="retry" />
        <q-btn data-guide-id="orders-esoz-annul" v-if="info.canAnnul && can('EhealthReportAnnul') && can('EhealthReportAnnulPrepare')" flat dense color="negative" icon="block" :label="$tr('Анулювати')" :loading="busy" data-testid="ehealthAnnul" @click="annul" />
        <q-btn v-if="sessionLevel !== 'L2'" flat dense color="grey-8" icon="shield" :label="$tr('Увійти в ЄСОЗ')" data-testid="ehealthLogin" @click="$root.$emit('ehealth-login')" />
      </div>
      <q-list v-if="info.outbox && info.outbox.length" dense separator class="q-mt-sm" data-testid="ehealthPanelTasks">
        <q-item v-for="t in info.outbox" :key="t.id" :data-testid="`ehealthPanelTask-${t.id}`">
          <q-item-section>
            <q-item-label>{{ t.kindLabel }} · {{ t.statusLabel }}<span v-if="t.attempts"> {{ $tr('· спроб {0}', [t.attempts]) }}</span></q-item-label>
            <q-item-label v-if="t.lastError" caption class="text-negative">{{ t.lastError }}</q-item-label>
          </q-item-section>
          <q-item-section v-if="t.canCancel && can('EhealthOutboxTaskCancel')" side><q-btn flat dense size="sm" color="negative" :label="$tr('Скасувати')" :data-testid="`ehealthPanelCancel-${t.id}`" @click="cancelTask(t)" /></q-item-section>
        </q-item>
      </q-list>
      <q-list v-if="info.submissions && info.submissions.length" dense separator class="q-mt-sm" data-testid="ehealthPanelHistory">
        <q-item v-for="s in info.submissions" :key="s.id">
          <q-item-section>
            <q-item-label>{{ s.kind === 'ANNUL' ? $tr('Анулювання') : $tr('Відправка') }} · {{ s.label }}</q-item-label>
            <q-item-label caption>
              <span v-if="s.signedByName">{{ $tr('Підписав {0} {1} · {2}', [s.signedByName, _f('datetime')(s.signedOn), s.certSerial]) }}</span>
              <span v-if="s.ehealthReportId"> {{ $tr('· ID ЄСОЗ {0}…', [s.ehealthReportId.slice(0, 8)]) }}</span>
            </q-item-label>
          </q-item-section>
        </q-item>
      </q-list>
    </div>
    <conclusion-dialog v-if="can('OrderConclusionRead')" v-model="conclusionOpen" :order-id="orderId" @saved="load" />
    <batch-signing-key-dialog :visible-dialog="!!pending" @keyReady="onKeyReady" @closeDialog="pending = null" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { describeApiError } from '../../services/http';
import { getOperationAccessLevel } from '../../services/securityService';
import ConclusionDialog from './ConclusionDialog.vue';
import BatchSigningKeyDialog from '../signing/BatchSigningKeyDialog.vue';
import { signGlobalWidget } from '../../services/signing/global-sign-widget';
import { signBatchData, packageBytes, signerOf } from '../../services/signing/batch-sign-data';
import { BATCH_SIGN_METHOD } from '../../services/signing/batch-sign-methods';

const COLORS = { NOT_SENT: 'grey-6', READY_TO_SIGN: 'orange-7', SIGNED: 'orange-7', PROCESSING: 'primary', REGISTERED: 'teal-6', COMPLETED: 'positive', ERROR: 'negative', AUTH_REQUIRED: 'deep-orange-6', ANNULLED: 'grey-7', REJECTED: 'negative' };

export default {
  name: 'EhealthSubmitPanel',
  components: { ConclusionDialog, BatchSigningKeyDialog },
  props: { orderId: { type: String, required: true } },
  data () { return { info: {}, busy: false, session: {}, conclusionOpen: false, pending: null }; },
  computed: {
    color () { return COLORS[this.info.status] || 'grey-6'; },
    sessionLevel () { return this.session.level || 'L0'; }
  },
  created () {
    this.load();
    this.$root.$on('ehealth-status', this.onSession);
    this.$api.ehealthSession().then(this.onSession).catch(() => this.onSession({}));
  },
  beforeDestroy () { this.$root.$off('ehealth-status', this.onSession); },
  methods: {
    can (op) { return getOperationAccessLevel(this.$store.state.context.rights, op) > 0; },
    onSession (s) { this.session = s || {}; },
    async load () { try { this.info = await this.$api.ehealthOrderStatus(this.orderId); } catch (e) { this.info = {}; } },
    async run (fn, ok) {
      this.busy = true;
      try {
        const r = await fn();
        if (ok) this.$q.notify({ type: r && r.ehealthStatus === 'ERROR' ? 'warning' : 'positive', message: ok });
      } catch (e) {
        const info = describeApiError(e);
        this.$q.notify({ type: 'negative', message: info.message, timeout: 5000 });
        if (e.apiStatus === 401 || e.apiStatus === 403) this.$root.$emit('ehealth-login');
      } finally {
        this.busy = false;
        this.load();
        this.$root.$emit('ehealth-refresh');
      }
    },
    // Підпис КЕП: у режимах імітації — тестовий підпис сервера; інакше — ключ користувача в браузері (файл, токен або віджет),
    // як у пакетному підписі. Пакет підписується в тому вигляді, в якому його підготував сервер.
    withKey (action) {
      if (this.info.simulated) return this.run(() => action(async (kind, reason) => {
        const r = await this.$api.ehealthMockSign(this.orderId, { kind, reason });
        return { signedData: r.signedData, signer: r.signer || this.session.testCertificate };
      }));
      this.pending = action;
    },
    onKeyReady ({ method, certificate }) {
      const action = this.pending;
      this.pending = null;
      if (!action) return;
      const frame = method === BATCH_SIGN_METHOD.WIDGET ? signGlobalWidget.signWidget() : null;
      this.run(() => action(async (kind, reason, prepared) => {
        const pkg = prepared && prepared.submission && prepared.submission.package;
        if (!pkg) throw new Error(_tr('Пакет для підпису не підготовлено'));
        const signedData = await signBatchData({ method, dataToSign: packageBytes(pkg), frame });
        if (!signedData) throw new Error(_tr('Помилка під час підписання'));
        return { signedData, signer: signerOf(certificate) };
      })).finally(() => signGlobalWidget.disappearingSignWidgetFrame(true));
    },
    submit () {
      this.withKey(async sign => {
        const prepared = await this.$api.ehealthPrepare(this.orderId);
        const s = await sign('submit', null, prepared);
        const r = await this.$api.ehealthSubmit(this.orderId, { signedData: s.signedData, signer: s.signer });
        this.$q.notify({ type: 'positive', message: _tr('Звіт поставлено в чергу відправки') });
        return r;
      });
    },
    retry () { return this.run(() => this.$api.ehealthRetry(this.orderId), _tr('Задачу повернуто в чергу')); },
    cancelTask (t) { return this.run(() => this.$api.ehealthCancelTask(t.id), _tr('Задачу скасовано')); },
    annul () {
      this.$q.dialog({ title: _tr('Анулювати звіт в ЄСОЗ?'), message: _tr('Анулювання підписується КЕП; буде створено новий звіт для повторної відправки'), prompt: { model: '', type: 'text', label: _tr('Причина') }, cancel: true })
        .onOk(reason => {
          if (!reason) return;
          this.withKey(async sign => {
            const prepared = await this.$api.ehealthAnnulPrepare(this.orderId, { reason });
            const s = await sign('annul', reason, prepared);
            const r = await this.$api.ehealthAnnul(this.orderId, { signedData: s.signedData, signer: s.signer, reason });
            this.$q.notify({ type: 'positive', message: _tr('Анулювання поставлено в чергу') });
            return r;
          });
        });
    }
  }
};
</script>
