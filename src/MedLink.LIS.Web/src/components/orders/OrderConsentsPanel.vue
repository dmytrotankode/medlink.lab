<template>
  <div class="medlink-card q-mb-md" data-testid="orderConsents" data-guide-id="order-card-consents">
    <div class="medlink-card__title">
      <span><q-icon name="verified_user" class="q-mr-xs" />{{ $tr('Згоди на передачу даних') }}</span>
      <span class="text-caption text-grey-7">{{ activeLabel }}</span>
    </div>
    <div class="q-pa-sm">
      <q-list v-if="items.length" dense separator>
        <q-item v-for="c in items" :key="c.id" :data-testid="`consent-${c.recipientKind}`">
          <q-item-section avatar><q-icon :name="c.isActive ? 'check_circle' : (c.granted ? 'history' : 'block')" :color="c.isActive ? 'positive' : 'grey-6'" /></q-item-section>
          <q-item-section>
            <q-item-label>{{ c.recipientLabel }}<span v-if="c.recipientName" class="text-grey-7"> · {{ c.recipientName }}</span></q-item-label>
            <q-item-label caption>
              {{ c.granted ? $tr('Надано') : $tr('Відмова') }} · {{ methodLabel(c.method) }}<span v-if="c.documentRef"> {{ $tr('· документ {0}', [c.documentRef]) }}</span> · {{ formatDateTime(c.recordedAt) }}
              <span v-if="c.revokedAt" class="text-negative"> {{ $tr('· відкликано {0}', [formatDateTime(c.revokedAt)]) }}</span>
            </q-item-label>
          </q-item-section>
          <q-item-section v-if="canManage && !c.revokedAt" side>
            <q-btn flat dense size="sm" color="negative" icon="undo" :label="$tr('Відкликати')" :loading="busy === c.id" data-testid="consentRevoke" @click="revoke(c)" />
          </q-item-section>
        </q-item>
      </q-list>
      <div v-else class="text-caption text-grey-7">{{ $tr('Згод не зафіксовано. Якщо клініка вимагає згоду, дані замовлення не передаються клініці, страховій чи зовнішній лабораторії.') }}</div>
      <div v-if="canManage" class="row q-col-gutter-sm items-end q-mt-sm" data-testid="consentForm">
        <div class="col-12 col-sm-3"><q-select v-model="form.recipientKind" :options="kinds" emit-value map-options dense outlined :label="$tr('Отримувач')" data-testid="consentKind" /></div>
        <div class="col-12 col-sm-3"><q-select v-model="form.method" :options="methods" emit-value map-options dense outlined :label="$tr('Спосіб згоди')" data-testid="consentMethod" /></div>
        <div class="col-12 col-sm-3"><q-input v-model="form.recipientName" dense outlined :label="$tr('Назва отримувача')" /></div>
        <div class="col-12 col-sm-3"><q-input v-model="form.documentRef" dense outlined :label="$tr('№ документа згоди')" /></div>
        <div class="col-12 row items-center q-gutter-sm">
          <q-toggle v-model="form.granted" dense color="positive" :label="form.granted ? $tr('Згоду надано') : $tr('Пацієнт відмовив')" />
          <q-space />
          <q-btn dense unelevated color="primary" icon="add" :label="$tr('Зафіксувати згоду')" :loading="busy === 'new'" data-testid="consentAdd" @click="add" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { allows } from '../../utils/resultRules';
import { formatDateTime } from '../../utils/format';

const METHODS = [{ label: _tr('Письмова'), value: 'WRITTEN' }, { label: _tr('Електронна'), value: 'ELECTRONIC' }, { label: _tr('Усна'), value: 'VERBAL' }];

/** Згоди пацієнта на передачу даних замовлення третім сторонам (FR-REF-005): клініці, страховій, зовнішній лабораторії. */
export default {
  name: 'OrderConsentsPanel',
  props: { orderId: { type: String, required: true } },
  data () {
    return {
      items: [],
      busy: null,
      form: { recipientKind: 'CLINIC', method: 'WRITTEN', recipientName: '', documentRef: '', granted: true },
      kinds: [{ label: _tr('Клініка-направник'), value: 'CLINIC' }, { label: _tr('Страхова компанія'), value: 'INSURER' }, { label: _tr('Зовнішня лабораторія'), value: 'EXTERNAL_LAB' }],
      methods: METHODS
    };
  },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'OrderConsentManage'); },
    activeLabel () {
      const active = this.items.filter(c => c.isActive).map(c => c.recipientLabel);
      return active.length ? _tr('чинні: {0}', [active.join(', ')]) : '';
    }
  },
  watch: { orderId: { immediate: true, handler () { this.load(); } } },
  methods: {
    formatDateTime,
    methodLabel (m) { const x = METHODS.find(o => o.value === m); return x ? x.label : m; },
    async load () { try { this.items = (await this.$api.orderConsents(this.orderId)) || []; } catch (e) { this.items = []; } },
    async add () {
      this.busy = 'new';
      try {
        await this.$api.addOrderConsent(this.orderId, { ...this.form, recipientName: this.form.recipientName || null, documentRef: this.form.documentRef || null });
        this.$q.notify({ type: 'positive', message: _tr('Згоду зафіксовано') });
        this.form = { ...this.form, recipientName: '', documentRef: '', granted: true };
        await this.load();
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зафіксувати згоду') }); } finally { this.busy = null; }
    },
    revoke (c) {
      this.$q.dialog({ title: _tr('Відкликати згоду'), message: _tr('Згоду на передачу даних ({0}) буде відкликано. Історія зберігається.', [c.recipientLabel]), cancel: true }).onOk(async () => {
        this.busy = c.id;
        try { await this.$api.revokeOrderConsent(this.orderId, c.id); this.$q.notify({ type: 'positive', message: _tr('Згоду відкликано') }); await this.load(); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося відкликати згоду') }); } finally { this.busy = null; }
      });
    }
  }
};
</script>
