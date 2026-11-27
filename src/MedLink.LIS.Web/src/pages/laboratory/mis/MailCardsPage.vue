<!--
  ТЗ 29 (FR-TND-020, FR-TND-037): РМК — картки листів із направленнями (IMAP), створення направлення з вкладення, відповідь з ЛІС;
  пам’ять зіставлення лікарів і організацій ЄСОЗ з довідниками ЛІС.
-->
<template>
  <div data-testid="mailCardsPage">
    <page-header title="Пошта направлень (РМК)" icon="fas fa-envelope-open-text" subtitle="Листи з направленнями, створення направлення з вкладення, відповідь, зіставлення лікарів ЄСОЗ" :breadcrumbs="[{ label: 'Пошта направлень' }]">
      <q-btn v-if="canProcess" data-guide-id="mail-poll" flat dense color="primary" icon="mark_email_unread" label="Отримати пошту" :loading="polling" @click="poll" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm">
      <q-tab data-guide-id="mail-tab-cards" name="cards" icon="mail" :label="`Картки (${cards.length})`" />
      <q-tab data-guide-id="mail-tab-parties" name="parties" icon="link" :label="`Зіставлення ЄСОЗ (${parties.length})`" />
    </q-tabs>

    <div v-show="tab === 'cards'" class="row q-col-gutter-md">
      <div class="col-12 col-md-5">
        <q-banner v-if="!configured" dense class="bg-orange-1 text-grey-9 q-mb-sm">Поштову скриньку не налаштовано (Lab:Mail:Imap). Картки можна лише переглядати.</q-banner>
        <div class="row q-gutter-sm q-mb-sm">
          <q-select data-guide-id="mail-status-filter" v-model="status" dense outlined clearable emit-value map-options :options="statusOptions" label="Статус" style="min-width: 160px" @input="load" />
          <q-input v-model="search" dense outlined clearable label="Пошук" @keyup.enter="load" />
        </div>
        <q-list bordered separator class="medlink-card" data-testid="mailList">
          <q-item v-for="c in cards" :key="c.id" data-guide-id="mail-item" clickable :active="!!current && current.id === c.id" @click="open(c)">
            <q-item-section>
              <q-item-label>{{ c.subject }}</q-item-label>
              <q-item-label caption>{{ c.number }} · {{ c.fromName || c.fromAddress }} · {{ c.receivedAt | datetime }}</q-item-label>
            </q-item-section>
            <q-item-section side><q-badge :label="c.statusLabel" :color="c.status === 'NEW' ? 'primary' : c.status === 'PROCESSED' ? 'positive' : 'grey-7'" /></q-item-section>
          </q-item>
          <q-item v-if="!cards.length"><q-item-section class="text-grey-7">Листів немає</q-item-section></q-item>
        </q-list>
      </div>

      <div class="col-12 col-md-7">
        <div v-if="current" class="medlink-card q-pa-md" data-testid="mailCard">
          <div class="text-subtitle1">{{ current.subject }} <q-badge :label="current.statusLabel" color="grey-7" /></div>
          <div class="text-caption text-grey-7 q-mb-sm">{{ current.number }} · від {{ current.fromName }} &lt;{{ current.fromAddress }}&gt; · {{ current.receivedAt | datetime }}</div>
          <pre class="mail-body">{{ current.bodyText }}</pre>
          <div class="q-my-sm">
            <q-chip v-for="a in current.attachments" :key="a.id" clickable icon="attach_file" :label="`${a.fileName} (${Math.round(a.sizeBytes / 1024) || 1} КБ)`" @click="download(a)" />
          </div>
          <div class="row q-gutter-sm q-mb-sm">
            <q-select data-guide-id="mail-card-status" v-model="current.status" :disable="!canProcess" dense outlined emit-value map-options :options="statusOptions" label="Статус" style="min-width: 170px" @input="saveStatus" />
            <q-btn v-if="!current.orderId && canProcess" data-guide-id="mail-create-order" unelevated color="primary" icon="note_add" label="Створити направлення з вкладення" :disable="!current.attachments.length" @click="openOrderDialog" />
            <q-chip v-else-if="current.orderId" icon="assignment_turned_in" color="positive" text-color="white" :label="`Направлення ${current.orderNumber || ''}`" />
          </div>
          <div class="text-subtitle2">Відповіді</div>
          <div v-for="r in current.replies" :key="r.id" class="text-body2 q-mb-xs"><q-icon name="reply" /> {{ r.sentAt | datetime }} · {{ r.toAddress }} · {{ r.status }} — {{ r.body }}</div>
          <div v-if="canReply" class="row q-gutter-sm items-start q-mt-xs">
            <q-input data-guide-id="mail-reply-text" v-model="reply" dense outlined type="textarea" autogrow label="Відповідь відправнику" class="col" />
            <q-btn data-guide-id="mail-reply-send" unelevated color="primary" icon="send" label="Надіслати" :disable="!reply.trim()" @click="sendReply" />
          </div>
        </div>
        <div v-else class="text-grey-7 q-pa-md">Оберіть лист зі списку</div>
      </div>
    </div>

    <div v-show="tab === 'parties'" class="medlink-card q-pa-sm" data-testid="partiesPanel">
      <div class="text-caption text-grey-7 q-mb-sm">Ідентифікатор лікаря чи закладу з ЄСОЗ, який збігається з довідником ЛІС, пов’язується автоматично; решту зіставляє оператор — вибір запам’ятовується.</div>
      <div v-if="canParty" class="row q-gutter-sm items-center q-mb-sm">
        <q-select data-guide-id="party-kind" v-model="pKind" dense outlined emit-value map-options :options="[{ label: 'Лікар', value: 'DOCTOR' }, { label: 'Організація', value: 'ORGANIZATION' }]" label="Тип" style="min-width: 150px" />
        <q-input data-guide-id="party-ehealth-id" v-model="pEhealth" dense outlined label="Ідентифікатор ЄСОЗ" style="min-width: 260px" />
        <q-input data-guide-id="party-local-id" v-model="pLocal" dense outlined label="Ідентифікатор у ЛІС" style="min-width: 260px" />
        <q-btn data-guide-id="party-save" unelevated color="primary" icon="save" label="Запам’ятати" :disable="!pEhealth || !pLocal" @click="remember" />
      </div>
      <q-table :data="parties" :columns="pColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 20 }" no-data-label="Зіставлень немає">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right"><q-btn v-if="canParty" flat dense size="sm" color="negative" icon="delete" @click="removeParty(props.row)" /></q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="orderDialog">
      <q-card style="min-width: 460px">
        <q-card-section class="text-h6">Створити направлення з листа</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="att" dense outlined emit-value map-options :options="attachmentOptions" label="Вкладення (скан направлення)" />
          <q-input data-guide-id="mail-order-patient" v-model="patientId" dense outlined label="Пацієнт (ідентифікатор)" />
          <q-input data-guide-id="mail-order-intervention" v-model="interventionCode" dense outlined label="Код інтервенції" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="mail-order-save" unelevated color="primary" label="Створити" :disable="!att || !patientId || !interventionCode" @click="createOrder" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

export default {
  name: 'MailCardsPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'cards', cards: [], configured: true, status: null, search: '', current: null, polling: false, reply: '',
      orderDialog: false, att: null, patientId: '', interventionCode: '',
      parties: [], pKind: 'DOCTOR', pEhealth: '', pLocal: '',
      statusOptions: [{ label: 'Нова', value: 'NEW' }, { label: 'В роботі', value: 'IN_PROGRESS' }, { label: 'Оброблена', value: 'PROCESSED' }, { label: 'В архіві', value: 'ARCHIVED' }],
      pColumns: [
        { name: 'kind', label: 'Тип', field: r => (r.kind === 'DOCTOR' ? 'Лікар' : 'Організація'), align: 'left' },
        { name: 'ehealth', label: 'ЄСОЗ', field: 'ehealthId', align: 'left' },
        { name: 'local', label: 'ЛІС', field: r => r.name || r.localId, align: 'left' },
        { name: 'by', label: 'Спосіб', field: 'matchedBy', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    /** Опитування скриньки, статус, створення направлення — MailCardsProcess; відповідь — MailCardsReply; ручне зіставлення — EhealthPartyMapManage */
    canProcess () { return allows(this.rights, 'MailCardsProcess'); },
    canReply () { return allows(this.rights, 'MailCardsReply'); },
    canParty () { return allows(this.rights, 'EhealthPartyMapManage'); },
    attachmentOptions () { return (this.current ? this.current.attachments : []).map(a => ({ label: a.fileName, value: a.id })); }
  },
  created () { this.load(); },
  methods: {
    async load () {
      const r = await this.callApi(() => this.$api.mailCards({ status: this.status, search: this.search }));
      if (r) { this.cards = r.items || []; this.configured = r.configured !== false; }
      const p = await this.callApi(() => this.$api.partyMap(), { silent: true });
      if (p) this.parties = p;
    },
    async open (c) { const r = await this.callApi(() => this.$api.mailCard(c.id)); if (r) { this.current = r; this.reply = ''; } },
    async poll () {
      this.polling = true;
      const r = await this.callApi(() => this.$api.pollMail());
      this.polling = false;
      if (!r) return;
      if (r.configured === false) this.$q.notify({ type: 'warning', message: 'Поштову скриньку не налаштовано' });
      else this.$q.notify({ type: 'positive', message: `Нових карток: ${r.created || 0}` });
      this.load();
    },
    async saveStatus (v) { if (await this.callApi(() => this.$api.updateMailCard(this.current.id, { status: v }), { success: 'Статус змінено' })) this.load(); },
    async download (a) {
      const blob = await this.callApi(() => this.$api.mailAttachmentBlob(this.current.id, a.id));
      if (!blob) return;
      const url = URL.createObjectURL(blob); const el = document.createElement('a'); el.href = url; el.download = a.fileName; el.click(); URL.revokeObjectURL(url);
    },
    openOrderDialog () { this.att = this.current.attachments.length ? this.current.attachments[0].id : null; this.orderDialog = true; },
    async createOrder () {
      const body = { attachmentId: this.att, referral: { context: 'AMBULATORY', source: 'PARTNER', patientId: this.patientId, items: [{ interventionCode: this.interventionCode }] } };
      if (await this.callApi(() => this.$api.createOrderFromMail(this.current.id, body), { success: 'Направлення створено' })) { this.orderDialog = false; this.open(this.current); this.load(); }
    },
    async sendReply () { if (await this.callApi(() => this.$api.replyMailCard(this.current.id, { body: this.reply }), { success: 'Відповідь надіслано' })) { this.open(this.current); } },
    async remember () {
      if (await this.callApi(() => this.$api.rememberParty({ kind: this.pKind, ehealthId: this.pEhealth, localId: this.pLocal }), { success: 'Зіставлення збережено' })) { this.pEhealth = ''; this.pLocal = ''; this.load(); }
    },
    async removeParty (row) { if (await this.callApi(() => this.$api.deleteParty(row.id), { success: 'Зіставлення видалено' })) this.load(); }
  }
};
</script>

<style scoped>
.mail-body { white-space: pre-wrap; font-family: inherit; background: #f6f7f9; padding: 8px; border-radius: 4px; max-height: 220px; overflow: auto; }
</style>
