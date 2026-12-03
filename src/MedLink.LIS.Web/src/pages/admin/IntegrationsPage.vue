<template>
  <div data-testid="integrationsPage">
    <page-header :title="$tr('Інтеграції')" icon="fas fa-plug" :breadcrumbs="[{ label: $tr('Інтеграції') }]" />
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <!-- адреса FHIR R4 потрібна на всіх вкладках: її передають МІС і для API-клієнтів, і для підписок -->
    <div v-if="summary.fhirEndpoint" class="row items-center q-mb-xs q-gutter-x-xs">
      <div class="text-body2">{{ $tr('FHIR R4') }}: <b data-testid="intFhirEndpoint">{{ summary.fhirEndpoint }}</b></div>
      <q-btn flat dense round size="sm" icon="content_copy" @click="copy(summary.fhirEndpoint)" />
    </div>
    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm" narrow-indicator>
      <q-tab name="clients" :label="$tr('API-клієнти')" data-testid="intTabClients" />
      <q-tab name="fhir" :label="$tr('FHIR-підписки')" data-testid="intTabFhir" />
      <q-tab name="webhooks" :label="$tr('Вебхуки подій')" data-testid="intTabWebhooks" />
      <q-tab name="deliveries" :label="$tr('Журнал доставки')" data-testid="intTabDeliveries" />
      <q-tab name="calls" :label="$tr('Звернення')" data-testid="intTabCalls" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated keep-alive>
      <!-- API-клієнти й ключі -->
      <q-tab-panel name="clients" class="q-pa-none">
        <div v-if="canManage" class="row items-center q-mb-sm q-gutter-sm">
          <q-space />
          <q-btn color="primary" icon="add" :label="$tr('Новий клієнт')" data-testid="intClientNew" @click="openClient()" />
        </div>
        <q-table :data="summary.clients" :columns="clientColumns" row-key="id" dense flat bordered :loading="loading" :no-data-label="$tr('Клієнтів ще немає')" :pagination="{ rowsPerPage: 20 }" data-testid="intClients">
          <template v-slot:body-cell-keys="p">
            <q-td :props="p">
              <span v-if="!p.row.keys.length" class="text-grey">—</span>
              <div v-for="k in p.row.keys" :key="k.id">…{{ k.keyHint }} <span class="text-grey-7">{{ $tr('до') }} {{ date(k.expiresAt) }}</span></div>
            </q-td>
          </template>
          <template v-slot:body-cell-state="p">
            <q-td :props="p"><q-chip dense :color="p.row.isActive ? 'positive' : 'grey'" text-color="white">{{ p.row.isActive ? $tr('Активний') : $tr('Вимкнено') }}</q-chip></q-td>
          </template>
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <template v-if="canManage && p.row.isActive">
                <q-btn flat dense size="sm" icon="edit" :title="$tr('Змінити')" @click="openClient(p.row)" />
                <q-btn flat dense size="sm" icon="vpn_key" :label="$tr('Новий ключ')" :data-testid="'intClientRotate-' + p.row.id" @click="rotate(p.row)" />
                <q-btn flat dense size="sm" color="negative" icon="block" :label="$tr('Вимкнути')" @click="disableClient(p.row)" />
              </template>
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Підписки FHIR -->
      <q-tab-panel name="fhir" class="q-pa-none">
        <q-table :data="summary.fhirSubscriptions" :columns="fhirColumns" row-key="id" dense flat bordered :loading="loading" :no-data-label="$tr('Підписок ще немає')" :pagination="{ rowsPerPage: 20 }" data-testid="intFhirSubs">
          <template v-slot:body-cell-status="p">
            <q-td :props="p">
              <q-chip dense :color="statusColor(p.row.status)" text-color="white">{{ p.row.statusLabel }}</q-chip>
              <div v-if="p.row.error" class="text-negative text-caption ellipsis" style="max-width: 260px" :title="p.row.error">{{ p.row.error }}</div>
            </q-td>
          </template>
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <template v-if="canManage">
                <q-btn flat dense size="sm" icon="send" :label="$tr('Перевірити')" :data-testid="'intFhirTest-' + p.row.id" @click="testFhir(p.row)" />
                <q-btn v-if="p.row.status !== 'off'" flat dense size="sm" icon="pause" :label="$tr('Вимкнути')" @click="toggleFhir(p.row, false)" />
                <q-btn v-else flat dense size="sm" icon="play_arrow" :label="$tr('Увімкнути')" @click="toggleFhir(p.row, true)" />
              </template>
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Вебхуки подій -->
      <q-tab-panel name="webhooks" class="q-pa-none">
        <div class="row q-mb-sm">
          <q-space />
          <q-btn v-if="canManage" color="primary" icon="add" :label="$tr('Новий вебхук')" data-testid="intWebhookNew" @click="openWebhook()" />
        </div>
        <q-table :data="summary.webhooks" :columns="webhookColumns" row-key="id" dense flat bordered :loading="loading" :no-data-label="$tr('Вебхуків ще немає')" :pagination="{ rowsPerPage: 20 }" data-testid="intWebhooks">
          <template v-slot:body-cell-events="p">
            <q-td :props="p" style="white-space: normal; max-width: 360px">{{ p.row.events.map(eventLabel).join(', ') }}</q-td>
          </template>
          <template v-slot:body-cell-state="p">
            <q-td :props="p">
              <q-chip dense :color="p.row.isActive ? 'positive' : 'grey'" text-color="white">{{ p.row.isActive ? $tr('Активний') : $tr('Вимкнено') }}</q-chip>
              <div v-if="p.row.lastError" class="text-negative text-caption ellipsis" style="max-width: 220px" :title="p.row.lastError">{{ p.row.lastError }}</div>
            </q-td>
          </template>
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <template v-if="canManage">
                <q-btn flat dense size="sm" icon="send" :label="$tr('Надіслати тестову подію')" :data-testid="'intWebhookTest-' + p.row.id" @click="testWebhook(p.row)" />
                <q-btn flat dense size="sm" icon="edit" :title="$tr('Змінити')" @click="openWebhook(p.row)" />
                <q-btn flat dense size="sm" icon="vpn_key" :title="$tr('Новий секрет')" @click="rotateSecret(p.row)" />
                <q-btn flat dense size="sm" color="negative" icon="delete" :title="$tr('Видалити')" @click="deleteWebhook(p.row)" />
              </template>
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Журнал доставки -->
      <q-tab-panel name="deliveries" class="q-pa-none">
        <div class="row items-center q-mb-sm q-gutter-sm">
          <q-btn-toggle v-model="deliveryStatus" dense unelevated toggle-color="primary" :options="deliveryFilter" @input="loadDeliveries" />
          <q-space />
          <q-btn flat dense icon="refresh" @click="loadDeliveries" />
        </div>
        <q-table :data="deliveries" :columns="deliveryColumns" row-key="id" dense flat bordered :loading="loadingDeliveries" :no-data-label="$tr('Доставок ще немає')" :pagination="{ rowsPerPage: 25 }" data-testid="intDeliveries">
          <template v-slot:body-cell-status="p">
            <q-td :props="p">
              <q-chip dense :color="deliveryColor(p.row.status)" text-color="white">{{ deliveryLabel(p.row.status) }}</q-chip>
              <div v-if="p.row.lastError" class="text-negative text-caption ellipsis" style="max-width: 260px" :title="p.row.lastError">{{ p.row.lastError }}</div>
            </q-td>
          </template>
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <q-btn v-if="canManage && p.row.status !== 'DELIVERED'" flat dense size="sm" icon="replay" :label="$tr('Повторити')" :data-testid="'intRetry-' + p.row.id" @click="retry(p.row)" />
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Звернення до FHIR -->
      <q-tab-panel name="calls" class="q-pa-none">
        <q-table :data="calls" :columns="callColumns" row-key="id" dense flat bordered :loading="loadingCalls" :no-data-label="$tr('Звернень ще не було')" :pagination="{ rowsPerPage: 25 }" data-testid="intCalls">
          <template v-slot:body-cell-status="p">
            <q-td :props="p"><span :class="p.row.status >= 400 ? 'text-negative' : 'text-positive'">{{ p.row.status }}</span></q-td>
          </template>
        </q-table>
      </q-tab-panel>
    </q-tab-panels>

    <!-- Клієнт -->
    <q-dialog v-model="clientDialog">
      <q-card style="min-width: 440px">
        <q-card-section class="text-h6">{{ issued ? $tr('Ключ клієнта') : (clientForm.id ? $tr('Клієнт') : $tr('Новий клієнт')) }}</q-card-section>
        <q-card-section v-if="!issued" class="q-gutter-sm">
          <q-input v-model="clientForm.name" outlined dense :label="$tr('Назва системи')" data-testid="intClientName" />
          <q-option-group v-model="clientForm.scope" :options="scopeOptions" />
          <q-select v-model="clientForm.payerId" :options="payers" option-value="id" option-label="name" emit-value map-options clearable outlined dense :label="$tr('Платник замовлень')" />
          <q-input v-if="!clientForm.id" v-model.number="clientForm.days" type="number" outlined dense :label="$tr('Строк дії ключа, діб')" />
        </q-card-section>
        <q-card-section v-else>
          <q-input :value="issued.key" readonly outlined dense data-testid="intNewKey">
            <template v-slot:append><q-btn flat dense round icon="content_copy" @click="copy(issued.key)" /></template>
          </q-input>
          <div class="text-negative text-caption q-mt-xs">{{ $tr('Після закриття вікна ключ більше не буде показано.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="issued ? $tr('Закрити') : $tr('Скасувати')" v-close-popup />
          <q-btn v-if="!issued" color="primary" :label="$tr('Зберегти')" :disable="!clientForm.name" data-testid="intClientSave" @click="saveClient" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Вебхук -->
    <q-dialog v-model="webhookDialog">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">{{ secret ? $tr('Секрет підпису') : (webhookForm.id ? $tr('Вебхук') : $tr('Новий вебхук')) }}</q-card-section>
        <q-card-section v-if="!secret" class="q-gutter-sm">
          <q-input v-model="webhookForm.name" outlined dense :label="$tr('Назва')" data-testid="intWebhookName" />
          <q-input v-model="webhookForm.url" outlined dense :label="$tr('Адреса (https://…)')" data-testid="intWebhookUrl" />
          <q-select v-model="webhookForm.events" :options="summary.eventTypes" option-value="code" option-label="label" emit-value map-options multiple use-chips outlined dense :label="$tr('Події')" data-testid="intWebhookEvents" />
          <q-toggle v-model="webhookForm.isActive" :label="$tr('Активний')" />
        </q-card-section>
        <q-card-section v-else>
          <q-input :value="secret" readonly outlined dense data-testid="intWebhookSecret">
            <template v-slot:append><q-btn flat dense round icon="content_copy" @click="copy(secret)" /></template>
          </q-input>
          <div class="text-negative text-caption q-mt-xs">{{ $tr('Після закриття вікна секрет більше не буде показано.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="secret ? $tr('Закрити') : $tr('Скасувати')" v-close-popup />
          <q-btn v-if="!secret" color="primary" :label="$tr('Зберегти')" :disable="!webhookForm.name || !webhookForm.url || !webhookForm.events.length" data-testid="intWebhookSave" @click="saveWebhook" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { copyToClipboard } from 'quasar';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';

const fmt = v => (v ? new Date(v).toLocaleString('uk-UA') : '—');

export default {
  name: 'IntegrationsPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'clients',
      summary: { fhirEndpoint: '', clients: [], fhirSubscriptions: [], webhooks: [], eventTypes: [] },
      deliveries: [], calls: [], payers: [], loadingDeliveries: false, loadingCalls: false, deliveryStatus: '',
      clientDialog: false, clientForm: {}, issued: null,
      webhookDialog: false, webhookForm: { events: [] }, secret: null,
      clientColumns: [
        { name: 'name', label: _tr('Система'), field: 'name', align: 'left', sortable: true },
        { name: 'scope', label: _tr('Дані'), field: 'scopeLabel', align: 'left' },
        { name: 'payer', label: _tr('Платник'), field: r => r.payerName || '—', align: 'left' },
        { name: 'keys', label: _tr('Ключі'), field: 'keys', align: 'left' },
        { name: 'orders', label: _tr('Замовлень'), field: 'ordersCount', align: 'right' },
        { name: 'used', label: _tr('Останнє звернення'), field: r => fmt(r.lastUsedAt), align: 'left' },
        { name: 'state', label: _tr('Стан'), field: 'isActive', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ],
      fhirColumns: [
        { name: 'client', label: _tr('Клієнт'), field: 'clientName', align: 'left' },
        { name: 'criteria', label: _tr('Критерій'), field: 'criteria', align: 'left' },
        { name: 'endpoint', label: _tr('Адреса'), field: 'endpoint', align: 'left', classes: 'ellipsis', style: 'max-width: 280px' },
        { name: 'delivered', label: _tr('Доставлено'), field: 'deliveredCount', align: 'right' },
        { name: 'queued', label: _tr('У черзі'), field: 'queued', align: 'right' },
        { name: 'last', label: _tr('Остання доставка'), field: r => fmt(r.lastDeliveredAt), align: 'left' },
        { name: 'status', label: _tr('Стан'), field: 'status', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ],
      webhookColumns: [
        { name: 'name', label: _tr('Назва'), field: 'name', align: 'left', sortable: true },
        { name: 'url', label: _tr('Адреса'), field: 'url', align: 'left', classes: 'ellipsis', style: 'max-width: 280px' },
        { name: 'events', label: _tr('Події'), field: 'events', align: 'left' },
        { name: 'secret', label: _tr('Секрет'), field: r => '…' + r.secretHint, align: 'left' },
        { name: 'last', label: _tr('Остання доставка'), field: r => fmt(r.lastDeliveredAt), align: 'left' },
        { name: 'state', label: _tr('Стан'), field: 'isActive', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ],
      deliveryColumns: [
        { name: 'at', label: _tr('Час події'), field: r => fmt(r.at), align: 'left' },
        { name: 'kind', label: _tr('Канал'), field: r => (r.kind === 'FHIR' ? 'FHIR' : _tr('Вебхук')), align: 'left' },
        { name: 'subscription', label: _tr('Отримувач'), field: r => r.subscriptionName || '—', align: 'left' },
        { name: 'event', label: _tr('Подія'), field: r => (r.isTest ? _tr('Тестова подія') : r.eventLabel), align: 'left' },
        { name: 'order', label: _tr('Замовлення'), field: r => r.orderNumber || '—', align: 'left' },
        { name: 'attempts', label: _tr('Спроб'), field: 'attempts', align: 'right' },
        { name: 'http', label: 'HTTP', field: r => r.httpStatus || '—', align: 'right' },
        { name: 'status', label: _tr('Стан'), field: 'status', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ],
      callColumns: [
        { name: 'at', label: _tr('Час'), field: r => fmt(r.at), align: 'left' },
        { name: 'client', label: _tr('Клієнт'), field: r => r.clientName || '—', align: 'left' },
        { name: 'method', label: _tr('Метод'), field: 'method', align: 'left' },
        { name: 'path', label: _tr('Ресурс'), field: 'path', align: 'left' },
        { name: 'status', label: _tr('Код'), field: 'status', align: 'right' },
        { name: 'note', label: _tr('Примітка'), field: r => r.note || '', align: 'left', classes: 'ellipsis', style: 'max-width: 320px' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canManage () { return getOperationAccessLevel(this.rights, 'IntegrationsManage') > 0; },
    scopeOptions () {
      return [
        { label: _tr('Лише замовлення, надіслані цим клієнтом'), value: 'OWN' },
        { label: _tr('Усі замовлення лабораторії'), value: 'ALL' }
      ];
    },
    deliveryFilter () {
      return [
        { label: _tr('Усі'), value: '' },
        { label: _tr('У черзі'), value: 'QUEUED' },
        { label: _tr('Помилки'), value: 'FAILED' },
        { label: _tr('Доставлено'), value: 'DELIVERED' }
      ];
    }
  },
  watch: {
    tab (v) {
      if (v === 'deliveries') this.loadDeliveries();
      if (v === 'calls') this.loadCalls();
    }
  },
  created () { this.load(); },
  methods: {
    date (v) { return v ? new Date(v).toLocaleDateString('uk-UA') : '—'; },
    eventLabel (code) { const e = this.summary.eventTypes.find(x => x.code === code); return e ? e.label : code; },
    statusColor (s) { return { active: 'positive', error: 'negative', off: 'grey' }[s] || 'orange'; },
    deliveryColor (s) { return { DELIVERED: 'positive', FAILED: 'negative' }[s] || 'orange'; },
    deliveryLabel (s) { return { DELIVERED: _tr('Доставлено'), FAILED: _tr('Помилка'), QUEUED: _tr('У черзі') }[s] || s; },
    async load () {
      const res = await this.callApi(() => this.$api.integrations());
      if (res) this.summary = res;
      if (this.tab === 'deliveries') this.loadDeliveries();
      if (this.tab === 'calls') this.loadCalls();
    },
    async loadDeliveries () {
      this.loadingDeliveries = true;
      try {
        const res = await this.callApi(() => this.$api.integrationDeliveries({ status: this.deliveryStatus || undefined }), { silent: true });
        if (res) this.deliveries = res;
      } finally { this.loadingDeliveries = false; }
    },
    async loadCalls () {
      this.loadingCalls = true;
      try {
        const res = await this.callApi(() => this.$api.integrationCalls(), { silent: true });
        if (res) this.calls = res;
      } finally { this.loadingCalls = false; }
    },
    async openClient (row) {
      this.issued = null;
      this.clientForm = row
        ? { id: row.id, name: row.name, scope: row.scope, payerId: row.payerId }
        : { name: '', scope: 'OWN', payerId: null, days: 365 };
      if (!this.payers.length) {
        const p = await this.callApi(() => this.$api.payers(), { silent: true });
        this.payers = p || [];
      }
      this.clientDialog = true;
    },
    async saveClient () {
      const f = this.clientForm;
      if (f.id) {
        const r = await this.callApi(() => this.$api.integrationUpdateClient(f.id, { name: f.name, scope: f.scope, payerId: f.payerId || '' }), { success: _tr('Збережено') });
        if (r) { this.clientDialog = false; await this.load(); }
        return;
      }
      const r = await this.callApi(() => this.$api.integrationCreateClient({ name: f.name, scope: f.scope, payerId: f.payerId, days: f.days }));
      if (r) { this.issued = r; await this.load(); }
    },
    rotate (row) {
      this.$q.dialog({ title: _tr('Видати новий ключ?'), message: _tr('Попередній ключ «{0}» діятиме ще 24 години.', [row.name]), cancel: true, ok: { label: _tr('Видати'), color: 'primary' } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.integrationRotateClient(row.id));
          if (r) { this.clientForm = { id: row.id, name: row.name }; this.issued = r; this.clientDialog = true; await this.load(); }
        });
    },
    disableClient (row) {
      this.$q.dialog({ title: _tr('Вимкнути клієнта?'), message: _tr('Ключі «{0}» буде відкликано, підписки вимкнено.', [row.name]), cancel: true, ok: { label: _tr('Вимкнути'), color: 'negative' } })
        .onOk(async () => { const r = await this.callApi(() => this.$api.integrationDisableClient(row.id), { success: _tr('Клієнта вимкнено') }); if (r) await this.load(); });
    },
    async toggleFhir (row, on) {
      const r = await this.callApi(() => this.$api.integrationFhirSubscription(row.id, on));
      if (r) await this.load();
    },
    async testFhir (row) {
      const r = await this.callApi(() => this.$api.integrationFhirSubscriptionTest(row.id));
      if (r) this.notifyDelivery(r);
    },
    openWebhook (row) {
      this.secret = null;
      this.webhookForm = row
        ? { id: row.id, name: row.name, url: row.url, events: [...row.events], isActive: row.isActive }
        : { name: '', url: '', events: this.summary.eventTypes.filter(e => ['RESULT_FINAL', 'RESULT_CORRECTED', 'CRITICAL_RESULT'].includes(e.code)).map(e => e.code), isActive: true };
      this.webhookDialog = true;
    },
    async saveWebhook () {
      const f = this.webhookForm;
      const body = { name: f.name, url: f.url, events: f.events, isActive: f.isActive };
      if (f.id) {
        const r = await this.callApi(() => this.$api.integrationUpdateWebhook(f.id, body), { success: _tr('Збережено') });
        if (r) { this.webhookDialog = false; await this.load(); }
        return;
      }
      const r = await this.callApi(() => this.$api.integrationCreateWebhook(body));
      if (r) { this.secret = r.secret; await this.load(); }
    },
    rotateSecret (row) {
      this.$q.dialog({ title: _tr('Новий секрет підпису?'), message: _tr('Отримувач «{0}» має одразу перейти на новий секрет.', [row.name]), cancel: true, ok: { label: _tr('Змінити'), color: 'primary' } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.integrationRotateWebhookSecret(row.id));
          if (r) { this.webhookForm = { id: row.id, events: [] }; this.secret = r.secret; this.webhookDialog = true; await this.load(); }
        });
    },
    deleteWebhook (row) {
      this.$q.dialog({ title: _tr('Видалити вебхук?'), message: _tr('Події більше не надсилатимуться на «{0}».', [row.name]), cancel: true, ok: { label: _tr('Видалити'), color: 'negative' } })
        .onOk(async () => { await this.callApi(() => this.$api.integrationDeleteWebhook(row.id), { success: _tr('Вебхук видалено') }); await this.load(); });
    },
    async testWebhook (row) {
      const r = await this.callApi(() => this.$api.integrationTestWebhook(row.id));
      if (r) { this.notifyDelivery(r); await this.load(); }
    },
    async retry (row) {
      const r = await this.callApi(() => this.$api.integrationRetryDelivery(row.kind, row.id));
      if (r) { this.notifyDelivery(r); await this.loadDeliveries(); }
    },
    notifyDelivery (r) {
      if (r.status === 'DELIVERED') this.$q.notify({ type: 'positive', message: _tr('Доставлено (HTTP {0})', [r.httpStatus]) });
      else this.$q.notify({ type: 'negative', message: r.lastError || _tr('Не доставлено') });
    },
    copy (text) { copyToClipboard(text).then(() => this.$q.notify({ type: 'positive', message: _tr('Скопійовано') })); }
  }
};
</script>
