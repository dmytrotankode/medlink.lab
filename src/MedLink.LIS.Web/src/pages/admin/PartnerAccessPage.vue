<template>
  <div data-testid="partnerAccessPage">
    <page-header :title="$tr('Доступ до порталів лікаря й клініки')" icon="fas fa-key" :breadcrumbs="[{ label: $tr('Доступ до порталів') }]">
      <q-btn data-guide-id="partner-keys-issue-btn" v-if="canIssue" color="primary" icon="vpn_key" :label="$tr('Видати ключ')" data-testid="partnerIssueOpen" @click="openIssue" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <q-banner dense rounded class="bg-blue-1 text-blue-10 q-mb-md">
      {{ $tr('Портал відкривається за адресою') }} <b data-testid="partnerPortalUrl">{{ portalUrl }}</b>{{ $tr('. Лікар бачить результати пацієнтів, яких він направив; клініка — свої замовлення, етикетки, акти й може створювати замовлення. Ключ показується лише один раз: передайте його захищеним каналом. Загубили — відкличте й видайте новий.') }}
    </q-banner>
    <q-table data-guide-id="partner-keys-table" :data="keys" :columns="columns" row-key="id" dense flat bordered :loading="loading" :no-data-label="$tr('Ключів ще не видано')" data-testid="partnerKeys">
      <template v-slot:body-cell-state="p">
        <q-td :props="p"><q-chip dense :color="p.row.state === 'ACTIVE' ? 'positive' : 'grey'" text-color="white">{{ stateLabel(p.row.state) }}</q-chip></q-td>
      </template>
      <template v-slot:body-cell-actions="p">
        <q-td :props="p" class="text-right">
          <q-btn data-guide-id="partner-keys-revoke-btn" v-if="p.row.state === 'ACTIVE' && canRevoke" flat dense size="sm" color="negative" icon="block" :label="$tr('Відкликати')" :data-testid="'partnerRevoke-' + p.row.id" @click="revoke(p.row)" />
        </q-td>
      </template>
    </q-table>

    <q-dialog v-model="issueDialog">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ $tr('Ключ доступу до порталу') }}</q-card-section>
        <q-card-section v-if="!issuedKey" class="q-gutter-sm">
          <q-option-group data-guide-id="partner-keys-kind-group" v-model="form.kind" :options="kindOptions" inline />
          <q-select data-guide-id="partner-keys-subject-select" v-if="form.kind === 'DOCTOR'" v-model="form.subjectId" :options="doctors" option-value="id" option-label="label" emit-value map-options outlined dense use-input @filter="filterDoctors" :label="$tr('Лікар-замовник')" data-testid="partnerSubject" />
          <q-select data-guide-id="partner-keys-subject-select" v-else v-model="form.subjectId" :options="clients" option-value="id" option-label="name" emit-value map-options outlined dense :label="$tr('Клініка-клієнт')" data-testid="partnerSubject" />
          <q-input v-model="form.issuedTo" outlined dense :label="$tr('Кому передано (ПІБ, посада)')" />
          <q-input v-model.number="form.days" type="number" outlined dense :label="$tr('Строк дії, діб')" hint="1–730" />
        </q-card-section>
        <q-card-section v-else>
          <div class="text-caption text-grey-8 q-mb-xs">{{ $tr('Ключ для «{0}» (діє до {1}):', [issuedKey.subjectName, new Date(issuedKey.expiresAt).toLocaleDateString('uk-UA')]) }}</div>
          <q-input data-guide-id="partner-keys-new-key-view" :value="issuedKey.key" readonly outlined dense data-testid="partnerNewKey">
            <template v-slot:append><q-btn flat dense round icon="content_copy" @click="copy(issuedKey.key)" /></template>
          </q-input>
          <div class="text-negative text-caption q-mt-xs">{{ $tr('Після закриття вікна ключ більше не буде показано.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="issuedKey ? $tr('Закрити') : $tr('Скасувати')" v-close-popup @click="issuedKey = null" />
          <q-btn data-guide-id="partner-keys-issue-save" v-if="!issuedKey" color="primary" :label="$tr('Видати')" :disable="!form.subjectId" data-testid="partnerIssueSave" @click="issue" />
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
  name: 'PartnerAccessPage',
  mixins: [apiMixin],
  data () {
    return {
      keys: [], clients: [], allDoctors: [], doctors: [], issueDialog: false, issuedKey: null,
      form: { kind: 'DOCTOR', subjectId: null, issuedTo: '', days: 365 },
      columns: [
        { name: 'kind', label: _tr('Портал'), field: 'kindLabel', align: 'left' },
        { name: 'subject', label: _tr('Лікар / клініка'), field: 'subjectName', align: 'left' },
        { name: 'issuedTo', label: _tr('Кому передано'), field: 'issuedTo', align: 'left' },
        { name: 'hint', label: _tr('Ключ'), field: r => '…' + r.keyHint, align: 'left' },
        { name: 'expires', label: _tr('Діє до'), field: r => fmt(r.expiresAt), align: 'left' },
        { name: 'used', label: _tr('Останній вхід'), field: r => fmt(r.lastUsedAt), align: 'left' },
        { name: 'state', label: _tr('Стан'), field: 'state', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canIssue () { return getOperationAccessLevel(this.rights, 'PartnerKeyIssue') > 0; },
    canRevoke () { return getOperationAccessLevel(this.rights, 'PartnerKeyRevoke') > 0; },
    modules () { return this.$store.getters['context/modules'] || {}; },
    kindOptions () {
      return [
        { label: _tr('Лікар-замовник'), value: 'DOCTOR', disable: this.modules.doctorPortal !== true },
        { label: _tr('Клініка-клієнт'), value: 'CLINIC', disable: this.modules.clinicPortal !== true }
      ];
    },
    portalUrl () { return window.location.origin + this.$router.resolve({ name: 'partner-portal' }).href; }
  },
  created () { this.load(); },
  methods: {
    stateLabel (s) { return { ACTIVE: _tr('Діє'), REVOKED: _tr('Відкликано'), EXPIRED: _tr('Минув строк') }[s] || s; },
    async load () {
      const res = await this.callApi(() => this.$api.partnerKeys());
      if (res) this.keys = res;
    },
    async openIssue () {
      this.issuedKey = null;
      this.form = { kind: this.modules.doctorPortal === true ? 'DOCTOR' : 'CLINIC', subjectId: null, issuedTo: '', days: 365 };
      const [clients, employees] = await Promise.all([this.callApi(() => this.$api.getClients(), { silent: true }), this.callApi(() => this.$api.getEmployees(), { silent: true })]);
      this.clients = clients || [];
      this.allDoctors = (employees || []).map(e => ({ id: e.id, label: e.fullName || e.caption || e.name || e.id }));
      this.doctors = this.allDoctors;
      this.issueDialog = true;
    },
    filterDoctors (val, update) {
      update(() => { const v = (val || '').toLowerCase(); this.doctors = this.allDoctors.filter(d => d.label.toLowerCase().includes(v)); });
    },
    async issue () {
      const r = await this.callApi(() => this.$api.partnerIssueKey(this.form));
      if (r) { this.issuedKey = r; await this.load(); }
    },
    async revoke (k) {
      this.$q.dialog({ title: _tr('Відкликати ключ?'), message: _tr('Портал для «{0}» перестане відкриватися цим ключем.', [k.subjectName]), cancel: true, ok: { label: _tr('Відкликати'), color: 'negative' } })
        .onOk(async () => { const r = await this.callApi(() => this.$api.partnerRevokeKey(k.id), { success: _tr('Ключ відкликано') }); if (r) await this.load(); });
    },
    copy (text) { copyToClipboard(text).then(() => this.$q.notify({ type: 'positive', message: _tr('Скопійовано') })); }
  }
};
</script>
