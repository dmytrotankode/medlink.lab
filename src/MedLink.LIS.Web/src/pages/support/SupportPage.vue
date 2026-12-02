<template>
  <div class="support-page" data-testid="supportPage">
    <page-header :title="tr('Звернення до підтримки')" icon="fas fa-life-ring" :subtitle="tr('Опишіть проблему — версія, браузер і останні помилки додадуться автоматично')" :breadcrumbs="[{ label: tr('Допомога') }, { label: tr('Звернення до підтримки') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" data-guide-id="sup-refresh" @click="load" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-5">
        <div class="medlink-card" data-guide-id="sup-form">
          <div class="medlink-card__title"><span>{{ tr('Нове звернення') }}</span></div>
          <q-form class="q-pa-sm q-gutter-sm" @submit.prevent="submit">
            <q-input v-model="form.subject" dense outlined :label="tr('Тема *')" maxlength="300" :rules="[v => (v && v.trim().length >= 3) || tr('Вкажіть тему (щонайменше 3 символи)')]" data-guide-id="sup-subject" data-testid="supSubject" />
            <q-input v-model="form.description" type="textarea" outlined autogrow :label="tr('Опис проблеми *')" maxlength="4000" :rules="[v => (v && v.trim().length >= 10) || tr('Опишіть проблему (щонайменше 10 символів)')]" data-guide-id="sup-description" data-testid="supDescription" />
            <q-option-group v-model="form.severity" type="radio" inline :options="severityOptions" data-guide-id="sup-severity" />
            <div v-if="form.severity === 'URGENT'" class="text-caption text-negative">{{ tr('Екстрене звернення: реакція протягом {0} год. Для зупинки роботи лабораторії зателефонуйте {1}.', [regulation.urgentHours, channels.urgentPhone || channels.phone || tr('на гарячу лінію')]) }}</div>
            <div class="row q-col-gutter-sm">
              <div class="col-6"><q-input v-model="form.phone" dense outlined :label="tr('Телефон для зв’язку')" data-guide-id="sup-phone" /></div>
              <div class="col-6"><q-input v-model="form.contactEmail" dense outlined :label="tr('E-mail для відповіді')" data-guide-id="sup-email" /></div>
            </div>
            <div class="text-caption text-grey-7" data-guide-id="sup-autodata">
              {{ tr('Додається автоматично: версія ЛІС {0}, браузер, сторінка {1}', [version, $route.fullPath]) }}<span v-if="errorsPreview">{{ tr(', останні помилки ({0} рядків)', [errorsPreview]) }}</span>.
            </div>
            <q-btn type="submit" unelevated color="primary" icon="send" :label="tr('Надіслати')" :loading="saving" data-guide-id="sup-submit" data-testid="supSubmit" />
          </q-form>
        </div>

        <div class="medlink-card q-mt-sm" data-guide-id="sup-regulation">
          <div class="medlink-card__title"><span>{{ tr('Регламент і канали зв’язку') }}</span></div>
          <q-list dense class="q-pa-sm">
            <q-item><q-item-section>{{ tr('Планове звернення') }}</q-item-section><q-item-section side>{{ tr('реакція ≤ {0}', [regulation.plannedResponse]) }}</q-item-section></q-item>
            <q-item><q-item-section>{{ tr('Екстрене звернення') }}</q-item-section><q-item-section side>{{ tr('реакція ≤ {0}', [regulation.urgentResponse]) }}</q-item-section></q-item>
            <q-item v-if="channels.phone"><q-item-section avatar><q-icon name="call" /></q-item-section><q-item-section>{{ channels.phone }}<q-item-label v-if="channels.hours" caption>{{ channels.hours }}</q-item-label></q-item-section></q-item>
            <q-item v-if="channels.urgentPhone"><q-item-section avatar><q-icon name="phone_in_talk" color="negative" /></q-item-section><q-item-section>{{ tr('{0} (екстрені)', [channels.urgentPhone]) }}</q-item-section></q-item>
            <q-item v-if="channels.email"><q-item-section avatar><q-icon name="mail" /></q-item-section><q-item-section>{{ channels.email }}</q-item-section></q-item>
            <q-item v-if="channels.viber"><q-item-section avatar><q-icon name="chat" /></q-item-section><q-item-section>Viber: {{ channels.viber }}</q-item-section></q-item>
            <q-item v-if="channels.telegram"><q-item-section avatar><q-icon name="telegram" /></q-item-section><q-item-section>Telegram: {{ channels.telegram }}</q-item-section></q-item>
          </q-list>
        </div>

        <div v-if="isAdmin && bots.length" class="medlink-card q-mt-sm" data-guide-id="sup-bots" data-testid="supBots">
          <div class="medlink-card__title"><span>{{ tr('Боти Viber і Telegram') }}</span></div>
          <q-list dense class="q-pa-sm">
            <q-item v-for="b in bots" :key="b.channel">
              <q-item-section><q-item-label>{{ b.channel === 'TELEGRAM' ? 'Telegram' : 'Viber' }}</q-item-label><q-item-label caption>{{ b.hint }}</q-item-label></q-item-section>
              <q-item-section side>
                <q-badge :color="b.connected ? 'positive' : 'grey'" :label="b.connected ? tr('Підключено') : tr('Не підключено')" />
                <q-btn v-if="b.connected" flat dense size="sm" :label="tr('Зареєструвати вебхук')" data-guide-id="sup-bot-webhook" @click="registerWebhook(b.channel)" />
              </q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>

      <div class="col-12 col-md-7">
        <div class="medlink-card">
          <div class="medlink-card__title row items-center"><span>{{ isAdmin ? tr('Усі звернення') : tr('Мої звернення') }}</span><q-space />
            <q-select v-model="statusFilter" :options="statusOptions" emit-value map-options clearable dense outlined :label="tr('Стан')" style="width: 180px" data-guide-id="sup-filter-status" @input="load" />
          </div>
          <q-table :data="items" :columns="columns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="tr('Звернень ще немає')" data-guide-id="sup-table" data-testid="supTable">
            <template v-slot:body="props">
              <q-tr :props="props" class="cursor-pointer" @click="open(props.row)">
                <q-td key="number" :props="props"><b>{{ props.row.number }}</b></q-td>
                <q-td key="createdAt" :props="props">{{ formatDateTime(props.row.createdAt) }}</q-td>
                <q-td key="subject" :props="props">{{ props.row.subject }}</q-td>
                <q-td key="severity" :props="props"><q-badge :color="props.row.severity === 'URGENT' ? 'negative' : 'blue-grey'" :label="props.row.severity === 'URGENT' ? tr('Екстрене') : tr('Планове')" /></q-td>
                <q-td key="status" :props="props"><q-badge :color="statusColor(props.row.status)" :label="statusLabel(props.row.status)" data-guide-id="sup-row-status" /></q-td>
                <q-td key="due" :props="props" :class="props.row.isOverdue ? 'text-negative text-weight-bold' : ''">{{ formatDateTime(props.row.responseDueAt) }}</q-td>
              </q-tr>
            </template>
          </q-table>
        </div>
      </div>
    </div>

    <!-- Картка звернення -->
    <q-dialog v-model="detailOpen">
      <q-card v-if="detail" style="min-width: 560px; max-width: 760px" data-guide-id="sup-detail">
        <q-card-section class="row items-center">
          <div class="text-h6">{{ detail.number }} · {{ detail.subject }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-pt-none">
          <div class="text-caption text-grey-7">{{ tr('{0} · {1} · версія {2} · {3}', [formatDateTime(detail.createdAt), detail.authorName, detail.appVersion, detail.browser]) }}</div>
          <div class="q-my-sm" style="white-space: pre-wrap">{{ detail.description }}</div>
          <div v-if="detail.recentErrors" class="q-mb-sm"><div class="text-caption text-grey-7">{{ tr('Останні помилки') }}</div><pre class="text-caption">{{ detail.recentErrors }}</pre></div>
          <div class="text-caption">{{ tr('Доставка службі підтримки:') }} <b>{{ { SENT: 'надіслано e-mail', FAILED: 'помилка відправки', NOT_CONFIGURED: 'e-mail не налаштовано — звернення збережено в ЛІС' }[detail.deliveryStatus] }}</b><span v-if="detail.deliveryError"> ({{ detail.deliveryError }})</span></div>
          <div v-if="detail.supportNote" class="q-mt-sm bg-blue-1 q-pa-sm rounded-borders"><div class="text-caption text-grey-7">{{ tr('Відповідь підтримки') }}</div>{{ detail.supportNote }}</div>
          <div v-if="thread && thread.hasChannel" class="q-mt-md" data-guide-id="sup-bot-thread" data-testid="supBotThread">
            <div class="text-caption text-grey-7">{{ tr('Листування в {0}', [thread.channel === 'TELEGRAM' ? 'Telegram' : 'Viber']) }}<span v-if="thread.chatName"> · {{ thread.chatName }}</span></div>
            <div v-for="m in thread.items" :key="m.id" :class="['q-pa-xs q-my-xs rounded-borders', m.direction === 'IN' ? 'bg-grey-2' : 'bg-blue-1']">
              <div class="text-caption text-grey-7">{{ m.direction === 'IN' ? tr('Користувач') : tr('Підтримка') }} · {{ formatDateTime(m.at) }}<span v-if="m.deliveryStatus && m.deliveryStatus !== 'SENT'"> · {{ m.deliveryStatus | status }}</span></div>
              <div style="white-space: pre-wrap">{{ m.text }}</div>
            </div>
            <div v-if="isAdmin" class="row q-col-gutter-sm items-center q-mt-xs">
              <div class="col-9"><q-input v-model="botReply" dense outlined :label="tr('Відповідь у месенджер')" maxlength="4000" data-guide-id="sup-bot-reply-text" /></div>
              <div class="col-3"><q-btn unelevated color="primary" icon="send" :label="tr('Надіслати')" :disable="!botReply.trim()" :loading="saving" data-guide-id="sup-bot-reply" @click="sendBotReply" /></div>
            </div>
          </div>
          <div v-if="isAdmin" class="q-mt-md row q-col-gutter-sm items-center" data-guide-id="sup-admin-actions">
            <div class="col-4"><q-select v-model="newStatus" :options="statusOptions.filter(o => o.value)" emit-value map-options dense outlined :label="tr('Стан')" /></div>
            <div class="col-8"><q-input v-model="note" dense outlined :label="tr('Примітка / відповідь')" /></div>
            <div class="col-12"><q-btn unelevated color="primary" :label="tr('Зберегти стан')" :loading="saving" data-guide-id="sup-save-status" @click="saveStatus" /></div>
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '../../utils/platformText';
import Vue from 'vue';
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';
import { formatDateTime } from '../../utils/format';
import { recentErrors, installErrorLog } from '../../utils/platformErrors';

export default {
  name: 'SupportPage',
  mixins: [apiMixin],
  data () {
    return {
      info: {}, items: [], bots: [], thread: null, botReply: '', statusFilter: null, saving: false, detail: null, detailOpen: false, newStatus: null, note: '',
      form: { subject: '', description: '', severity: 'PLANNED', phone: '', contactEmail: '' },
      severityOptions: [{ value: 'PLANNED', label: _tr('Планове') }, { value: 'URGENT', label: _tr('Екстрене (зупинка роботи)') }],
      statusOptions: [{ value: 'NEW', label: _tr('Нове') }, { value: 'IN_PROGRESS', label: _tr('В роботі') }, { value: 'RESOLVED', label: _tr('Вирішено') }, { value: 'CLOSED', label: _tr('Закрито') }],
      columns: [
        { name: 'number', label: _tr('Номер'), align: 'left' }, { name: 'createdAt', label: _tr('Створено'), align: 'left' }, { name: 'subject', label: _tr('Тема'), align: 'left' },
        { name: 'severity', label: _tr('Критичність'), align: 'left' }, { name: 'status', label: _tr('Стан'), align: 'left' }, { name: 'due', label: _tr('Реакція до'), align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    // звернення всіх співробітників і боти підтримки бачить той, хто керує підтримкою (SupportManage)
    isAdmin () { return allows(this.rights, 'SupportManage'); },
    regulation () { return this.info.regulation || {}; },
    channels () { return this.info.channels || {}; },
    version () { return this.info.version || ''; },
    errorsPreview () { const e = recentErrors(); return e ? e.split('\n').length : 0; }
  },
  created () { installErrorLog(Vue); this.load(); },
  methods: {
    tr: _tr,
    formatDateTime,
    statusLabel (s) { return (this.statusOptions.find(o => o.value === s) || {}).label || s; },
    statusColor (s) { return { NEW: 'orange', IN_PROGRESS: 'primary', RESOLVED: 'positive', CLOSED: 'grey' }[s] || 'grey'; },
    async load () {
      const [info, list] = await Promise.all([this.callApi(() => this.$api.supportInfo(), { loading: false }), this.callApi(() => this.$api.supportRequests({ status: this.statusFilter, pageSize: 100 }))]);
      if (info) this.info = info;
      if (list) this.items = list.items || [];
      if (this.isAdmin) {
        const bots = await this.callApi(() => this.$api.supportBots(), { loading: false, silent: true });
        this.bots = bots ? bots.channels || [] : [];
      }
    },
    async submit () {
      this.saving = true;
      try {
        const res = await this.callApi(() => this.$api.createSupportRequest({
          ...this.form, browser: navigator.userAgent, recentErrors: recentErrors(), page: this.$route.fullPath
        }), { loading: false });
        if (res) {
          this.$q.notify({ type: 'positive', message: _tr('Звернення {0} створено{1}', [res.number, res.deliveryStatus === 'SENT' ? (' ' + _tr('і надіслано службі підтримки')) : '']), timeout: 5000 });
          this.form = { subject: '', description: '', severity: 'PLANNED', phone: this.form.phone, contactEmail: this.form.contactEmail };
          await this.load();
          this.open(res);
        }
      } finally { this.saving = false; }
    },
    async open (row) {
      this.detail = row; this.newStatus = row.status; this.note = row.supportNote || ''; this.detailOpen = true; this.thread = null; this.botReply = '';
      if (this.isAdmin) this.thread = (await this.callApi(() => this.$api.supportBotMessages(row.id), { loading: false, silent: true })) || null;
    },
    async sendBotReply () {
      this.saving = true;
      try {
        const res = await this.callApi(() => this.$api.supportBotReply(this.detail.id, { text: this.botReply.trim() }), { loading: false });
        if (res) {
          this.$q.notify({ type: res.deliveryStatus === 'SENT' ? 'positive' : 'warning', message: res.deliveryStatus === 'SENT' ? _tr('Відповідь надіслано в месенджер') : _tr('Відповідь збережено, але не доставлено: {0}', [res.error || res.deliveryStatus]) });
          this.botReply = '';
          this.thread = await this.callApi(() => this.$api.supportBotMessages(this.detail.id), { loading: false, silent: true });
        }
      } finally { this.saving = false; }
    },
    async registerWebhook (channel) {
      const res = await this.callApi(() => this.$api.supportBotWebhook(channel));
      if (res) this.$q.notify({ type: res.status === 'SENT' ? 'positive' : 'warning', message: res.status === 'SENT' ? _tr('Вебхук зареєстровано: {0}', [res.url]) : _tr('Вебхук не зареєстровано: {0}', [res.error || res.status]) });
    },
    async saveStatus () {
      this.saving = true;
      try {
        const res = await this.callApi(() => this.$api.setSupportStatus(this.detail.id, { status: this.newStatus, note: this.note }), { loading: false, success: _tr('Стан збережено') });
        if (res) { this.detail = res; await this.load(); }
      } finally { this.saving = false; }
    }
  }
};
</script>
