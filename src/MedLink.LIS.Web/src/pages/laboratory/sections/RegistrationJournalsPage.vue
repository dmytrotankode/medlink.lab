<template>
  <div class="reg-journals-page" data-testid="regJournalsPage">
    <page-header :title="$tr('Реєстраційні журнали')" icon="fas fa-book-open" :breadcrumbs="[{ label: $tr('Реєстраційні журнали') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn outline dense color="primary" icon="settings" :label="$tr('Журнали')" no-caps data-testid="regJournalsManage" :disable="!can.manage" @click="manageOpen = true" />
      <q-btn outline dense color="primary" icon="print" :label="$tr('Аркуш за день')" no-caps data-testid="regSheetOpen" :disable="!journalId" @click="sheetOpen = true" />
      <q-btn outline dense color="primary" icon="add" :label="$tr('Внести номер')" no-caps data-testid="regManualOpen" :disable="!can.correct || !orderLevelJournal" @click="openManual" />
      <q-btn outline dense color="primary" icon="grid_on" :label="$tr('Excel')" no-caps data-testid="regExcel" :disable="!journalId" @click="printJournal('xlsx')" />
      <q-btn unelevated dense color="primary" icon="picture_as_pdf" :label="$tr('Друк журналу')" no-caps data-testid="regPrint" :disable="!journalId" @click="printJournal()" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-3"><q-select v-model="sectionId" dense outlined clearable emit-value map-options :options="sectionOptions" :label="$tr('Підрозділ')" data-testid="regSection" @input="onSection" /></div>
      <div class="col-12 col-md-3"><q-select v-model="journalId" dense outlined clearable emit-value map-options :options="journalOptions" :label="$tr('Журнал')" data-testid="regJournal" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="from" dense outlined type="date" stack-label :label="$tr('З')" data-testid="regFrom" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="to" dense outlined type="date" stack-label :label="$tr('По')" data-testid="regTo" @input="load" /></div>
      <div class="col-12 col-md-2">
        <q-btn-group flat>
          <q-btn v-for="p in periods" :key="p.value" flat dense no-caps size="sm" :label="p.label" :data-testid="`regPeriod-${p.value}`" @click="setPeriod(p.value)" />
        </q-btn-group>
      </div>
      <div class="col-12 col-md-12"><q-input v-model="search" dense outlined clearable :placeholder="$tr('Пошук')" data-testid="regSearch" @input="searchDebounced"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
    </div>

    <div class="medlink-card">
      <div class="medlink-card__title"><span>{{ $tr('Записи') }}</span><span class="text-caption text-grey-6">{{ $tr('записів: {0}', [total]) }}</span></div>
      <q-table :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]" :no-data-label="$tr('Записів за вибраний період немає')" data-testid="regEntriesTable" @request="onRequest">
        <template v-slot:body-cell-regNumber="props">
          <q-td :props="props" class="no-wrap">
            <b class="mono" :class="{ 'reg-annulled': props.row.status === 'ANNULLED' }" data-testid="regEntryNumber">{{ props.row.regNumber }}</b>
            <q-icon v-if="props.row.numberChanged" name="edit" size="14px" color="grey-7" class="q-ml-xs" data-testid="regChangedMark"><q-tooltip>{{ $tr('Номер змінено') }}</q-tooltip></q-icon>
            <span v-if="props.row.numberSource === 'MANUAL'" class="text-caption text-grey-7 q-ml-xs" data-testid="regManualMark">{{ $tr('вручну') }}</span>
            <span v-if="props.row.isBackdated" class="text-caption text-amber-9 q-ml-xs" data-testid="regBackdatedMark">{{ $tr('після простою') }}</span>
          </q-td>
        </template>
        <template v-slot:body-cell-registeredAt="props"><q-td :props="props">{{ props.row.registeredAt | datetime }}</q-td></template>
        <template v-slot:body-cell-orderNumber="props"><q-td :props="props"><router-link v-if="props.row.orderId" :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary">{{ props.row.orderNumber }}</router-link></q-td></template>
        <template v-slot:body-cell-note="props">
          <q-td :props="props" class="text-caption">
            <div v-if="props.row.correctsEntryId">{{ $tr('Виправлення запису №') }} {{ props.row.correctsNumber }}: {{ props.row.correctionReason }}</div>
            <div v-if="props.row.isCorrected" class="text-orange-9">{{ $tr('Виправлено наступним записом') }}</div>
            <div v-if="props.row.note">{{ props.row.note }}</div>
            <div v-if="props.row.status === 'ANNULLED'" class="text-negative">{{ $tr('Анульовано') }}: {{ props.row.annulReason }}</div>
            <div v-if="props.row.isBackdated" class="text-grey-7">{{ $tr('внесено') }} {{ props.row.recordedAt | datetime }}</div>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn flat dense round size="sm" icon="more_vert" color="primary" :data-testid="`regMenu-${props.row.regNumber}`">
              <q-menu auto-close>
                <q-list dense style="min-width: 200px">
                  <q-item v-if="props.row.sourceKind === 'ORDER' && props.row.status !== 'ANNULLED'" clickable :disable="!can.correct" data-testid="regMenuChange" @click="openChange(props.row)"><q-item-section>{{ $tr('Змінити номер') }}</q-item-section></q-item>
                  <q-item clickable data-testid="regMenuHistory" @click="openHistory(props.row)"><q-item-section>{{ $tr('Історія номерів') }}</q-item-section></q-item>
                  <q-item clickable :disable="!can.correct" :data-testid="`regCorrect-${props.row.regNumber}`" @click="openCorrection(props.row)"><q-item-section>{{ $tr('Виправити') }}</q-item-section></q-item>
                  <q-item v-if="props.row.sourceKind === 'ORDER' && props.row.status !== 'ANNULLED'" clickable :disable="!can.correct" data-testid="regMenuAnnul" @click="openAnnul(props.row)"><q-item-section>{{ $tr('Анулювати') }}</q-item-section></q-item>
                </q-list>
              </q-menu>
            </q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="correctOpen" no-backdrop-dismiss>
      <q-card style="min-width: 520px; max-width: 96vw" data-testid="regCorrectDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="edit" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Виправлення запису') }} № {{ active && active.regNumber }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm" v-if="active">
          <q-input v-model="correction.patientName" outlined dense :label="$tr('ПІБ пацієнта')" />
          <q-input v-model="correction.testsText" outlined dense type="textarea" autogrow :label="$tr('Дослідження')" />
          <q-input v-model="correction.resultsText" outlined dense type="textarea" autogrow :label="$tr('Результат')" />
          <q-input v-model="correction.note" outlined dense :label="$tr('Примітка')" />
          <q-input v-model="correction.reason" outlined dense :label="$tr('Причина виправлення')" data-testid="regCorrectReason" />
          <div v-if="correctionError" class="text-negative">{{ correctionError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn color="primary" :label="$tr('Зберегти виправлення')" :loading="saving" :disable="!correction.reason" data-testid="regCorrectSave" @click="saveCorrection" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <reg-number-change-dialog v-model="changeOpen" :entry="active" @saved="onChanged" />
    <reg-number-history v-model="historyOpen" :entry="active" />
    <reg-journal-edit-dialog v-model="editOpen" :journal="editJournal" @saved="onJournalSaved" />

    <q-dialog v-model="annulOpen" no-backdrop-dismiss>
      <q-card style="min-width: 440px; max-width: 96vw" data-testid="regAnnulDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ $tr('Анулювати запис') }} № {{ active && active.regNumber }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section><q-input v-model="annulReason" outlined dense autofocus :label="$tr('Причина') + ' *'" data-testid="regAnnulReason" /><div v-if="annulError" class="text-negative q-mt-sm">{{ annulError }}</div></q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="negative" :label="$tr('Анулювати')" :loading="saving" :disable="!annulReason" data-testid="regAnnulSave" @click="saveAnnul" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="manualOpen" no-backdrop-dismiss>
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="regManualDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ $tr('Внести номер') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-input v-model="manualOrder" outlined dense autofocus :label="$tr('№ направлення або штрихкод') + ' *'" data-testid="regManualOrder" @keyup.enter="findManualOrder" @blur="findManualOrder" />
          <div v-if="manualOrderInfo" class="text-body2">{{ manualOrderInfo.orderNumber }} · {{ manualOrderInfo.patientName }}</div>
          <reg-number-field v-if="manualJournal" :key="manualKey" :journal="manualJournal" @input="manualInput = $event" />
          <div v-if="manualError" class="text-negative" data-testid="regManualError">{{ manualError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!manualOrderInfo" data-testid="regManualSave" @click="saveManual" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="sheetOpen">
      <q-card style="min-width: 420px; max-width: 96vw" data-testid="regSheetDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="print" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Аркуш для вклеювання') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-input v-model="sheetDate" outlined dense type="date" stack-label :label="$tr('Дата')" data-testid="regSheetDate" />
          <q-select v-model="sheetShift" outlined dense emit-value map-options :options="shiftOptions" :label="$tr('Зміна')" data-testid="regSheetShift" />
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn color="primary" icon="print" :label="$tr('Друкувати')" no-caps :disable="!sheetDate" data-testid="regSheetPrint" v-close-popup @click="printSheet" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="manageOpen" no-backdrop-dismiss>
      <q-card style="min-width: 720px; max-width: 96vw" data-testid="regManageDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="settings" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Журнали') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section>
          <q-list separator dense>
            <q-item v-for="j in journals" :key="j.id">
              <q-item-section>
                <q-item-label>{{ j.name }}</q-item-label>
                <q-item-label caption>{{ kindLabel(j.kind) }} · {{ j.sectionName || $tr('усі підрозділи') }} · {{ j.sampleNumber }} · {{ resetLabel(j.resetPeriod) }} · {{ $tr('записів') }}: {{ j.entriesCount }}</q-item-label>
              </q-item-section>
              <q-item-section side><q-btn flat dense round size="sm" icon="edit" color="primary" :data-testid="`regJournalEdit-${j.code}`" @click="openEdit(j)"><q-tooltip>{{ $tr('Редагувати') }}</q-tooltip></q-btn></q-item-section>
              <q-item-section side><q-toggle :value="j.isActive" dense @input="toggleActive(j)" /></q-item-section>
            </q-item>
          </q-list>
        </q-card-section>
        <q-separator />
        <q-card-section class="q-gutter-y-sm" data-testid="regJournalForm">
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="form.name" outlined dense :label="$tr('Назва')" data-testid="regFormName" /></div>
            <div class="col-6"><q-input v-model="form.code" outlined dense :label="$tr('Код')" data-testid="regFormCode" /></div>
            <div class="col-6"><q-select v-model="form.kind" outlined dense emit-value map-options :options="kindOptions" :label="$tr('Вид')" data-testid="regFormKind" /></div>
            <div class="col-6"><q-select v-model="form.labSectionId" outlined dense clearable emit-value map-options :options="sectionOptions" :label="$tr('Підрозділ')" data-testid="regFormSection" /></div>
            <div class="col-6"><q-input v-model="form.numberMask" outlined dense :label="$tr('Формат номера')" data-testid="regFormMask" /></div>
            <div class="col-6"><q-select v-model="form.resetPeriod" outlined dense emit-value map-options :options="resetOptions" :label="$tr('Обнулення')" data-testid="regFormReset" /></div>
          </div>
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn color="primary" icon="add" :label="$tr('Створити журнал')" no-caps :loading="saving" :disable="!form.name || !form.code" data-testid="regFormSave" @click="createJournal" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import { testsTextLabel, flagCodesToText } from '../../../utils/displayNames';
import { flagMeta } from '../../../utils/statuses';
import regNumberApi from '../../../services/regNumberApi';
import RegNumberChangeDialog from '../../../components/regjournal/RegNumberChangeDialog.vue';
import RegNumberHistory from '../../../components/regjournal/RegNumberHistory.vue';
import RegJournalEditDialog from '../../../components/regjournal/RegJournalEditDialog.vue';
import RegNumberField from '../../../components/regjournal/RegNumberField.vue';

const iso = d => { const z = new Date(d.getTime() - d.getTimezoneOffset() * 60000); return z.toISOString().slice(0, 10); };

const emptyForm = () => ({ name: '', code: '', kind: 'REFERRALS', labSectionId: null, numberMask: '{yyyy}-{seq6}', resetPeriod: 'YEAR' });

export default {
  name: 'RegistrationJournalsPage',
  components: { RegNumberChangeDialog, RegNumberHistory, RegJournalEditDialog, RegNumberField },
  mixins: [apiMixin],
  data () {
    const today = iso(new Date());
    return {
      journals: [], sections: [], rows: [], total: 0, sectionId: null, journalId: null, from: today, to: today, search: '', timer: null,
      changeOpen: false, historyOpen: false, editOpen: false, editJournal: null, annulOpen: false, annulReason: '', annulError: '',
      manualOpen: false, manualOrder: '', manualOrderInfo: null, manualJournal: null, manualInput: null, manualError: '', manualKey: 0, manualLookedUp: '',
      pagination: { page: 1, rowsPerPage: 50, rowsNumber: 0 },
      correctOpen: false, active: null, correction: {}, correctionError: '', saving: false,
      sheetOpen: false, sheetDate: today, sheetShift: 'day',
      manageOpen: false, form: emptyForm(), formError: '',
      columns: [
        { name: 'regNumber', label: _tr('Реєстр. №'), field: 'regNumber', align: 'left' },
        { name: 'registeredAt', label: _tr('Дата, час'), field: 'registeredAt', align: 'left' },
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'barcodes', label: _tr('Штрихкод / матеріал'), field: 'barcodes', align: 'left' },
        { name: 'patientName', label: _tr('Пацієнт / прилад'), field: r => r.patientName || r.origin || '', align: 'left' },
        { name: 'testsText', label: _tr('Дослідження'), field: r => this.testsLabel(r.testsText), align: 'left' },
        { name: 'resultsText', label: _tr('Результат'), field: r => this.resultsLabel(r.resultsText), align: 'left' },
        { name: 'executorName', label: _tr('Виконавець'), field: 'executorName', align: 'left' },
        { name: 'note', label: _tr('Примітка'), field: 'note', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    can () {
      const has = op => getOperationAccessLevel(this.rights, op) > 0;
      return { manage: has('SectionUpdate'), correct: has('JournalEntryStatusChange') };
    },
    sectionOptions () { return this.sections.map(s => ({ label: s.name, value: s.id })); },
    journalOptions () { return this.journals.filter(j => !this.sectionId || j.labSectionId === this.sectionId || !j.labSectionId).map(j => ({ label: j.name, value: j.id })); },
    kindOptions () { return [{ label: _tr('Реєстрація направлень і проб'), value: 'REFERRALS' }, { label: _tr('Журнал відділення'), value: 'SECTION' }, { label: _tr('Результати підрозділу'), value: 'SECTION_RESULTS' }, { label: _tr('Контроль якості'), value: 'QC' }]; },
    resetOptions () { return [{ label: _tr('Щороку'), value: 'YEAR' }, { label: _tr('Щомісяця'), value: 'MONTH' }, { label: _tr('Щодня'), value: 'DAY' }, { label: _tr('Ніколи'), value: 'NEVER' }]; },
    periods () { return [{ label: _tr('Сьогодні'), value: 'day' }, { label: _tr('Тиждень'), value: 'week' }, { label: _tr('Місяць'), value: 'month' }, { label: _tr('Рік'), value: 'year' }]; },
    orderLevelJournal () { const j = this.journals.find(x => x.id === this.journalId); return j && (j.kind === 'REFERRALS' || j.kind === 'SECTION') ? j : null; },
    shiftOptions () { return [{ label: _tr('Увесь день'), value: 'day' }, { label: _tr('Денна 08:00–20:00'), value: 'dayshift' }, { label: _tr('Нічна 20:00–08:00'), value: 'night' }]; }
  },
  created () { this.$store.dispatch('dictionaries/loadMany', ['tests']); this.init(); },
  beforeDestroy () { clearTimeout(this.timer); },
  methods: {
    // давні записи журналу зберігають «КОД Назва» і прапорець кодом; на екрані — лише назви
    testsLabel (text) { return testsTextLabel(text, this.$store.getters['dictionaries/testNames']); },
    resultsLabel (text) { return flagCodesToText(text, code => flagMeta(code).label); },
    kindLabel (k) { const o = this.kindOptions.find(x => x.value === k); return o ? o.label : k; },
    resetLabel (r) { const o = this.resetOptions.find(x => x.value === r); return o ? o.label.toLowerCase() : r; },
    setPeriod (p) {
      const now = new Date(); const start = new Date(now);
      if (p === 'week') start.setDate(now.getDate() - 6);
      if (p === 'month') start.setDate(1);
      if (p === 'year') { start.setMonth(0); start.setDate(1); }
      this.from = iso(start); this.to = iso(now); this.pagination.page = 1; this.load();
    },
    openChange (row) { this.active = row; this.changeOpen = true; },
    openHistory (row) { this.active = row; this.historyOpen = true; },
    openAnnul (row) { this.active = row; this.annulReason = ''; this.annulError = ''; this.annulOpen = true; },
    openEdit (j) { this.editJournal = j; this.editOpen = true; },
    onChanged () { this.notifyOk(_tr('Номер змінено')); this.load(); },
    async onJournalSaved () { this.journals = this.asList(await this.$api.registrationJournals()); this.notifyOk(_tr('Журнал збережено')); },
    async saveAnnul () {
      this.saving = true; this.annulError = '';
      try { await regNumberApi.annul(this.active.id, this.annulReason); this.annulOpen = false; this.load(); } catch (e) { this.annulError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    openManual () { this.manualOrder = ''; this.manualOrderInfo = null; this.manualInput = null; this.manualError = ''; this.manualJournal = null; this.manualLookedUp = ''; this.manualOpen = true; },
    async findManualOrder () {
      if (!this.manualOrder) return;
      // Enter і подальший blur не повинні шукати вдруге: повторний пошук перестворював поле номера і скидав «Ввести вручну».
      const q = this.manualOrder.trim();
      if (q === this.manualLookedUp) return;
      this.manualLookedUp = q;
      try {
        const res = await this.$api.getOrders({ search: this.manualOrder.trim(), pageSize: 1 });
        const o = (res.items || res || [])[0];
        this.manualOrderInfo = o ? { id: o.id, orderNumber: o.orderNumber, patientName: o.patientName || (o.patient && o.patient.caption) } : null;
        this.manualError = o ? '' : _tr('Направлення не знайдено');
        if (o) {
          const j = this.orderLevelJournal; const next = await regNumberApi.nextNumber(j.id);
          this.manualJournal = { journalId: j.id, journalName: j.name, allowManual: j.allowManual, nextNumber: next.nextNumber }; this.manualKey++;
        }
      } catch (e) { this.manualLookedUp = ''; this.manualError = e.userMessage || _tr('Помилка'); }
    },
    async saveManual () {
      this.saving = true; this.manualError = '';
      try {
        await regNumberApi.createEntry({ journalId: this.journalId, orderId: this.manualOrderInfo.id, ...(this.manualInput || {}) });
        this.manualOpen = false; this.notifyOk(_tr('Номер внесено')); this.load();
      } catch (e) { this.manualError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    async init () {
      const res = await Promise.allSettled([this.$api.registrationJournals(), this.$api.sections()]);
      if (res[0].status === 'fulfilled') this.journals = this.asList(res[0].value);
      if (res[1].status === 'fulfilled') this.sections = this.asList(res[1].value);
      this.load();
    },
    onSection () { if (this.journalId && !this.journalOptions.some(o => o.value === this.journalId)) this.journalId = null; this.load(); },
    searchDebounced () { clearTimeout(this.timer); this.timer = setTimeout(() => { this.pagination.page = 1; this.load(); }, 350); },
    onRequest (p) { this.pagination.page = p.pagination.page; this.pagination.rowsPerPage = p.pagination.rowsPerPage; this.load(); },
    async load () {
      this.loading = true;
      try {
        const res = await this.$api.registrationEntries({ journalId: this.journalId, sectionId: this.sectionId, from: this.from, to: this.to, search: this.search, page: this.pagination.page, pageSize: this.pagination.rowsPerPage });
        this.rows = res.items || []; this.total = res.total || 0; this.pagination.rowsNumber = this.total;
        this.apiError = null;
      } catch (e) { this.apiError = e.userMessage; } finally { this.loading = false; }
    },
    printJournal (format) { this.$openApiFile(this.$api.registrationJournalPrintUrl(this.journalId, { from: this.from, to: this.to, format })); },
    printSheet () {
      const shifts = { day: {}, dayshift: { shiftFromHour: 8, shiftToHour: 20 }, night: { shiftFromHour: 20, shiftToHour: 8 } };
      this.$openApiFile(this.$api.registrationJournalPrintUrl(this.journalId, { date: this.sheetDate, ...shifts[this.sheetShift] }));
    },
    openCorrection (row) { this.active = row; this.correction = { patientName: row.patientName, testsText: row.testsText, resultsText: row.resultsText, note: row.note, reason: '' }; this.correctionError = ''; this.correctOpen = true; },
    async saveCorrection () {
      this.saving = true; this.correctionError = '';
      try { await this.$api.correctRegistrationEntry(this.active.id, this.correction); this.correctOpen = false; this.notifyOk(_tr('Виправлення записано')); this.load(); } catch (e) { this.correctionError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    async createJournal () {
      this.saving = true; this.formError = '';
      try { await this.$api.createRegistrationJournal(this.form); this.form = emptyForm(); this.journals = this.asList(await this.$api.registrationJournals()); this.notifyOk(_tr('Журнал створено')); } catch (e) { this.formError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    async toggleActive (j) {
      try { await this.$api.updateRegistrationJournal(j.id, { code: j.code, name: j.name, kind: j.kind, labSectionId: j.labSectionId, numberMask: j.numberMask, resetPeriod: j.resetPeriod, formBasis: j.formBasis, isActive: !j.isActive }); this.journals = this.asList(await this.$api.registrationJournals()); } catch (e) { this.notifyError(e); }
    }
  }
};
</script>

<style scoped>
.reg-annulled { text-decoration: line-through; color: #8895a5; }
</style>
