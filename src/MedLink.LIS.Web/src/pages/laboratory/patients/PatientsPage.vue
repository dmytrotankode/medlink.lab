<template>
  <div class="patients-page" data-testid="patientsPage">
    <page-header :title="$tr('Пацієнти')" icon="fas fa-address-card" :breadcrumbs="[{ label: $tr('Пацієнти') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <q-btn v-if="canCreate" unelevated dense color="primary" icon="person_add" :label="$tr('Новий пацієнт')" data-testid="patientCreate" @click="openEdit()" />
    </page-header>

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-6">
        <q-input v-model="search" dense outlined clearable debounce="400" :placeholder="$tr('ПІБ, телефон або ІПН')" data-testid="patientSearch" @input="reload">
          <template v-slot:prepend><q-icon name="search" /></template>
        </q-input>
      </div>
    </div>

    <div class="medlink-card">
      <q-table :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]"
               :no-data-label="$tr('Пацієнтів не знайдено')" data-testid="patientsTable" @request="onRequest">
        <template v-slot:body-cell-name="props">
          <q-td :props="props"><a href="#" class="text-primary" @click.prevent="openCard(props.row)">{{ props.row.fullName }}</a></q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn v-if="canUpdate" flat dense round size="sm" icon="edit" color="primary" :aria-label="$tr('Редагувати')" :data-testid="`patientEdit-${props.row.id}`" @click="openEdit(props.row)"><q-tooltip>{{ $tr('Редагувати') }}</q-tooltip></q-btn>
            <q-btn v-if="canDuplicates" flat dense round size="sm" icon="person_search" color="grey-8" :aria-label="$tr('Дублікати')" :data-testid="`patientDups-${props.row.id}`" @click="openCard(props.row, 'duplicates')"><q-tooltip>{{ $tr('Дублікати') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <!-- Створення / редагування картки -->
    <q-dialog v-model="editOpen" persistent>
      <q-card style="min-width: 560px; max-width: 96vw">
        <q-card-section class="text-h6">{{ edit.id ? $tr('Редагування картки') : $tr('Новий пацієнт') }}</q-card-section>
        <q-card-section class="row q-col-gutter-sm">
          <div class="col-12 col-md-4"><q-input v-model="edit.lastName" dense outlined :label="$tr('Прізвище *')" data-testid="patientLastName" /></div>
          <div class="col-12 col-md-4"><q-input v-model="edit.firstName" dense outlined :label="$tr('Ім’я *')" data-testid="patientFirstName" /></div>
          <div class="col-12 col-md-4"><q-input v-model="edit.secondName" dense outlined :label="$tr('По батькові')" /></div>
          <div class="col-6 col-md-4"><q-input v-model="edit.birthDate" dense outlined type="date" stack-label :label="$tr('Дата народження')" data-testid="patientBirthDate" /></div>
          <div class="col-6 col-md-4"><q-select v-model="edit.gender" dense outlined emit-value map-options :options="genderOptions" :label="$tr('Стать')" /></div>
          <div class="col-12 col-md-4"><q-input v-model="edit.taxId" dense outlined :label="$tr('ІПН')" mask="##########" :disable="taxIdMasked" /></div>
          <div class="col-12 col-md-6"><q-input v-model="edit.phone" dense outlined :label="$tr('Телефон')" data-testid="patientPhone" /></div>
          <div class="col-12 col-md-6"><q-input v-model="edit.email" dense outlined type="email" :label="$tr('E-mail')" /></div>
          <div class="col-12"><q-input v-model="edit.address" dense outlined :label="$tr('Адреса')" /></div>
          <div v-if="editDups.length" class="col-12" data-testid="patientEditDuplicates">
            <q-banner dense rounded class="bg-orange-1 text-grey-9">
              <template v-slot:avatar><q-icon name="person_search" color="orange-9" /></template>
              {{ $tr('Схожі картки вже є в реєстрі') }}
              <div v-for="d in editDups" :key="d.patientId" class="q-mt-xs">
                <a href="#" class="text-primary" @click.prevent="openExisting(d.patientId)">{{ d.name }}</a>
                · {{ d.birthday ? formatDate(d.birthday) : '—' }} · <span class="text-grey-7">{{ (d.reasons || []).join(', ') }}</span>
              </div>
            </q-banner>
          </div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!edit.lastName || !edit.firstName" data-testid="patientSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Картка пацієнта: історія, згоди, дублікати -->
    <q-dialog v-model="cardOpen" maximized-on-mobile>
      <q-card style="width: 900px; max-width: 96vw" data-testid="patientCard">
        <q-card-section class="row items-center q-pb-none">
          <div class="col">
            <div class="text-h6">{{ card.fullName }}</div>
            <div class="text-grey-7">{{ card.birthDate ? formatDate(card.birthDate) : '—' }} · {{ genderLabel(card.gender) }}<span v-if="card.phone"> · {{ card.phone }}</span><span v-if="card.taxId"> · {{ $tr('ІПН') }} {{ card.taxId }}</span></div>
          </div>
          <q-btn v-if="canUpdate" flat dense color="primary" icon="edit" :label="$tr('Редагувати')" @click="openEdit(card)" />
          <q-btn flat dense round icon="close" v-close-popup />
        </q-card-section>
        <q-tabs v-model="cardTab" dense align="left" class="text-grey-8" active-color="primary" indicator-color="primary">
          <q-tab v-if="canHistory" name="history" :label="$tr('Історія')" data-testid="patientTabHistory" />
          <q-tab name="consents" :label="$tr('Згоди')" data-testid="patientTabConsents" />
          <q-tab v-if="canDuplicates" name="duplicates" :label="$tr('Дублікати')" data-testid="patientTabDuplicates" />
        </q-tabs>
        <q-separator />
        <q-tab-panels v-model="cardTab" animated style="min-height: 320px">
          <q-tab-panel v-if="canHistory" name="history">
            <q-table :data="history.orders || []" :columns="historyColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="$tr('Замовлень немає')" data-testid="patientHistory">
              <template v-slot:body-cell-orderNumber="props">
                <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.id } }">{{ props.row.orderNumber }}</router-link></q-td>
              </template>
              <template v-slot:body-cell-abnormal="props">
                <q-td :props="props"><q-chip v-if="props.row.abnormal" dense square color="red-1" text-color="red-9">{{ props.row.abnormal }}</q-chip><span v-else>—</span></q-td>
              </template>
            </q-table>
          </q-tab-panel>

          <q-tab-panel name="consents">
            <q-list dense separator data-testid="patientConsents">
              <q-item v-for="c in consents" :key="c.kind">
                <q-item-section>
                  <q-item-label>{{ consentLabel(c.kind) }}</q-item-label>
                  <q-item-label v-if="c.recorded" caption>{{ c.isGranted ? $tr('надано {0}', [formatDateTime(c.grantedAt)]) : $tr('відкликано {0}', [formatDateTime(c.revokedAt)]) }}</q-item-label>
                </q-item-section>
                <q-item-section side>
                  <q-toggle :value="c.isGranted" :disable="!canConsent" color="positive" :data-testid="`consent-${c.kind}`" @input="v => setConsent(c, v)" />
                </q-item-section>
              </q-item>
            </q-list>
          </q-tab-panel>

          <q-tab-panel v-if="canDuplicates" name="duplicates">
            <div v-if="!dups.length" class="text-grey-7" data-testid="patientNoDuplicates">{{ $tr('Схожих карток немає') }}</div>
            <q-list v-else dense separator data-testid="patientDuplicates">
              <q-item v-for="d in dups" :key="d.patientId">
                <q-item-section>
                  <q-item-label>{{ d.name }} · {{ d.birthday ? formatDate(d.birthday) : '—' }}<span v-if="d.phone"> · {{ d.phone }}</span></q-item-label>
                  <q-item-label caption>{{ (d.reasons || []).join(', ') }}</q-item-label>
                </q-item-section>
                <q-item-section side class="row no-wrap">
                  <div class="row no-wrap q-gutter-xs">
                    <q-btn flat dense no-caps color="primary" :label="$tr('Відкрити')" @click="openExisting(d.patientId)" />
                    <q-btn v-if="canMerge" flat dense no-caps color="negative" icon="call_merge" :label="$tr('Об’єднати')" :data-testid="`mergeInto-${d.patientId}`" @click="startMerge(d)" />
                  </div>
                </q-item-section>
              </q-item>
            </q-list>

            <div v-if="merge.preview" class="q-mt-md" data-testid="patientMergeBox">
              <div class="text-subtitle2">{{ $tr('Дублікат {0} буде приєднано до картки {1}', [merge.sourceName, merge.targetName]) }}</div>
              <q-btn-toggle v-model="merge.direction" dense no-caps unelevated class="q-my-xs" toggle-color="primary" color="white" text-color="grey-8"
                            :options="[{ value: 'intoThis', label: $tr('Залишити цю картку') }, { value: 'intoOther', label: $tr('Залишити іншу') }]" @input="loadMergePreview" />
              <div class="row q-gutter-sm q-mt-xs">
                <q-chip v-for="(n, k) in merge.preview.moves" :key="k" dense square>{{ moveLabels[k] || k }}: <b class="q-ml-xs">{{ n }}</b></q-chip>
              </div>
              <q-banner v-for="w in merge.preview.warnings" :key="w" dense rounded class="bg-orange-1 text-orange-10 q-mt-xs"><template v-slot:avatar><q-icon name="warning" /></template>{{ w }}</q-banner>
              <q-input v-model="merge.reason" dense outlined class="q-mt-sm" :label="$tr('Причина об’єднання *')" data-testid="patientMergeReason" />
              <q-checkbox v-if="merge.preview.ipnDiffers" v-model="merge.confirmDifferentIpn" color="negative" :label="$tr('Документи перевірено: це та сама особа попри різні ІПН')" />
              <q-checkbox v-model="merge.confirm" color="negative" :label="$tr('Розумію: об’єднання незворотне')" data-testid="patientMergeConfirm" />
              <div class="q-mt-sm">
                <q-btn unelevated color="negative" icon="call_merge" :label="$tr('Об’єднати картки')" :loading="merging" :disable="!merge.confirm || !merge.reason || (merge.preview.ipnDiffers && !merge.confirmDifferentIpn)" data-testid="patientMergeRun" @click="doMerge" />
                <q-btn flat :label="$tr('Скасувати')" @click="merge = emptyMerge()" />
              </div>
            </div>
          </q-tab-panel>
        </q-tab-panels>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import { formatDate, formatDateTime, genderLabel } from '../../../utils/format';

const CONSENT_LABELS = {
  DATA_PROCESSING: _tr('Обробка персональних даних'),
  RESULTS_PHONE: _tr('Результати телефоном'),
  RESULTS_SMS: _tr('Результати в SMS'),
  RESULTS_EMAIL: _tr('Результати на e-mail'),
  RESULTS_VIBER: _tr('Результати у Viber'),
  GENETIC_TESTING: _tr('Генетичне дослідження')
};
const emptyEdit = () => ({ id: null, lastName: '', firstName: '', secondName: '', birthDate: '', gender: null, phone: '', email: '', taxId: '', address: '' });
const emptyMerge = () => ({ other: null, direction: 'intoThis', preview: null, reason: '', confirm: false, confirmDifferentIpn: false, sourceName: '', targetName: '' });

export default {
  name: 'PatientsPage',
  mixins: [apiMixin],
  data () {
    return {
      search: '',
      rows: [],
      pagination: { page: 1, rowsPerPage: 25, rowsNumber: 0 },
      editOpen: false, edit: emptyEdit(), editDups: [], editDupTimer: null, saving: false,
      cardOpen: false, card: {}, cardTab: 'history', history: {}, consents: [], dups: [],
      merge: emptyMerge(), merging: false,
      genderOptions: [{ value: 'M', label: _tr('Чоловіча') }, { value: 'F', label: _tr('Жіноча') }],
      moveLabels: { orders: _tr('Замовлень'), results: _tr('Результатів'), notifications: _tr('Сповіщень'), consents: _tr('Згод'), insurances: _tr('Полісів'), referrals: _tr('Е-направлень'), paperReferrals: _tr('Паперових направлень'), diagnosticReports: _tr('Висновків'), criticalAlerts: _tr('Критичних (журнал)') },
      columns: [
        { name: 'name', label: _tr('ПІБ'), field: 'fullName', align: 'left' },
        { name: 'birthDate', label: _tr('Дата народження'), field: r => (r.birthDate ? formatDate(r.birthDate) : '—'), align: 'left' },
        { name: 'age', label: _tr('Вік'), field: r => (r.ageYears != null ? r.ageYears : '—'), align: 'left' },
        { name: 'gender', label: _tr('Стать'), field: r => genderLabel(r.gender), align: 'left' },
        { name: 'phone', label: _tr('Телефон'), field: r => r.phone || '—', align: 'left' },
        { name: 'taxId', label: _tr('ІПН'), field: r => r.taxId || '—', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      historyColumns: [
        { name: 'orderNumber', label: _tr('Замовлення'), align: 'left' },
        { name: 'orderDatetime', label: _tr('Дата'), field: r => formatDateTime(r.orderDatetime), align: 'left' },
        { name: 'profiles', label: _tr('Дослідження'), field: r => (r.profiles || []).join(', ') || '—', align: 'left' },
        { name: 'tests', label: _tr('Показників'), field: 'tests', align: 'left' },
        { name: 'abnormal', label: _tr('Відхилень'), align: 'left' },
        { name: 'releasedAt', label: _tr('Видано'), field: r => (r.releasedAt ? formatDateTime(r.releasedAt) : '—'), align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    can () { return op => getOperationAccessLevel(this.rights, op) > 0; },
    canCreate () { return this.can('PatientCreate'); },
    canUpdate () { return this.can('PatientUpdate'); },
    canDuplicates () { return this.can('PatientDuplicatesRead'); },
    canMerge () { return this.can('PatientMerge'); },
    canConsent () { return this.can('PatientConsentSet'); },
    canHistory () { return this.can('ResultsRead'); },
    taxIdMasked () { return !!(this.edit.id && (this.edit.taxId || '').includes('*')); }
  },
  watch: {
    edit: { deep: true, handler () { if (this.editOpen && !this.edit.id) { clearTimeout(this.editDupTimer); this.editDupTimer = setTimeout(this.checkEditDups, 500); } } }
  },
  created () { this.load(); },
  methods: {
    formatDate, formatDateTime, genderLabel, emptyMerge,
    consentLabel (k) { return CONSENT_LABELS[k] || k; },
    reload () { this.pagination.page = 1; this.load(); },
    onRequest ({ pagination }) { this.pagination = { ...this.pagination, page: pagination.page, rowsPerPage: pagination.rowsPerPage }; this.load(); },
    async load () {
      const res = await this.callApi(() => this.$api.patientsPage({ search: this.search || null, page: this.pagination.page, pageSize: this.pagination.rowsPerPage }));
      this.rows = this.asList(res);
      this.pagination.rowsNumber = this.asTotal(res, this.rows.length);
    },
    openEdit (row) {
      this.edit = row && row.id
        ? { id: row.id, lastName: row.lastName || '', firstName: row.firstName || '', secondName: row.secondName || '', birthDate: row.birthDate ? String(row.birthDate).substring(0, 10) : '', gender: row.gender || null, phone: row.phone || '', email: row.email || '', taxId: row.taxId || '', address: row.address || '' }
        : emptyEdit();
      this.editDups = [];
      this.editOpen = true;
    },
    async checkEditDups () {
      const e = this.edit;
      const phone = (e.phone || '').replace(/\D/g, '');
      if (!((e.lastName || '').trim().length >= 2 && (e.firstName || e.birthDate)) && (e.taxId || '').length !== 10 && phone.length < 9) { this.editDups = []; return; }
      try {
        const res = await this.$api.patientDuplicates({ lastName: e.lastName, firstName: e.firstName, birthday: e.birthDate || null, phone: phone || null, ipn: e.taxId || null });
        this.editDups = ((res && res.items) || []).slice(0, 5);
      } catch (err) { this.editDups = []; }
    },
    async save () {
      const e = this.edit;
      const body = { lastName: e.lastName.trim(), firstName: e.firstName.trim(), secondName: e.secondName || null, birthDate: e.birthDate || null, gender: e.gender, phone: e.phone || null, email: e.email || null, taxId: this.taxIdMasked ? null : (e.taxId || null), address: e.address || null };
      this.saving = true;
      try {
        const saved = e.id ? await this.$api.updatePatient(e.id, body) : await this.$api.createPatient(body);
        this.notifyOk(e.id ? _tr('Картку збережено') : _tr('Пацієнта додано'));
        this.editOpen = false;
        if (this.cardOpen && saved && saved.id === this.card.id) this.card = saved;
        this.load();
      } catch (err) { this.notifyError(err); } finally { this.saving = false; }
    },
    async openExisting (id) {
      const p = await this.callApi(() => this.$api.getPatient(id), { loading: false });
      if (p) { this.editOpen = false; this.openCard(p); }
    },
    async openCard (row, tab) {
      this.card = row; this.history = {}; this.consents = []; this.dups = []; this.merge = emptyMerge();
      this.cardTab = tab || (this.canHistory ? 'history' : 'consents');
      this.cardOpen = true;
      await Promise.allSettled([
        this.canHistory ? this.$api.patientHistory(row.id).then(h => { this.history = h || {}; }) : null,
        this.$api.patientConsents(row.id).then(c => { this.consents = (c && c.items) || []; }),
        this.canDuplicates ? this.$api.patientDuplicatesOf(row.id).then(d => { this.dups = (d && d.items) || []; }) : null
      ]);
    },
    async setConsent (c, granted) {
      const res = await this.callApi(() => this.$api.setPatientConsent(this.card.id, { kind: c.kind, isGranted: granted, source: 'PAPER' }), { loading: false });
      if (res) { c.isGranted = res.isGranted; c.grantedAt = res.grantedAt; c.revokedAt = res.revokedAt; c.recorded = true; }
    },
    startMerge (d) {
      this.merge = { ...emptyMerge(), other: d };
      this.loadMergePreview();
    },
    mergePair () {
      const other = this.merge.other;
      return this.merge.direction === 'intoThis'
        ? { sourceId: other.patientId, targetId: this.card.id, sourceName: other.name, targetName: this.card.fullName }
        : { sourceId: this.card.id, targetId: other.patientId, sourceName: this.card.fullName, targetName: other.name };
    },
    async loadMergePreview () {
      const p = this.mergePair();
      this.merge.confirm = false; this.merge.confirmDifferentIpn = false;
      const preview = await this.callApi(() => this.$api.patientMergePreview(p.sourceId, p.targetId), { loading: false });
      this.merge.preview = preview || null; this.merge.sourceName = p.sourceName; this.merge.targetName = p.targetName;
    },
    async doMerge () {
      const p = this.mergePair();
      this.merging = true;
      try {
        await this.$api.mergePatient(p.sourceId, { targetId: p.targetId, reason: this.merge.reason, confirm: this.merge.confirm, confirmDifferentIpn: this.merge.confirmDifferentIpn });
        this.notifyOk(_tr('Картки об’єднано'));
        const target = await this.$api.getPatient(p.targetId);
        this.load();
        this.openCard(target, 'history');
      } catch (e) { this.notifyError(e); } finally { this.merging = false; }
    }
  }
};
</script>
