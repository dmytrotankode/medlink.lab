<template>
  <div data-testid="retentionPage">
    <page-header :title="$tr('Зберігання й утилізація зразків')" icon="fas fa-dumpster" :breadcrumbs="[{ label: $tr('Біобанк') }, { label: $tr('Зберігання й утилізація') }]" />
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="retention-tabs">
      <q-tab name="due" icon="event_busy" :label="$tr('До утилізації')" data-guide-id="retention-tab-due" />
      <q-tab name="acts" icon="description" :label="$tr('Акти утилізації')" data-guide-id="retention-tab-acts" />
      <q-tab name="policies" icon="rule" :label="$tr('Політики зберігання')" data-guide-id="retention-tab-policies" />
    </q-tabs>
    <q-separator />
    <q-tab-panels v-model="tab" animated>
      <q-tab-panel name="due" class="q-pa-none q-pt-md">
        <div class="row q-col-gutter-sm items-end q-mb-sm">
          <div class="col-12 col-sm-3"><q-input v-model="dueDate" type="date" outlined dense :label="$tr('Станом на дату')" data-guide-id="disposal-date" @input="loadDue" /></div>
          <div class="col-12 col-sm-3"><q-select v-model="dueSection" :options="sectionOptions" emit-value map-options clearable outlined dense :label="$tr('Підрозділ')" @input="loadDue" /></div>
          <div class="col-12 col-sm-3"><q-select v-model="commissionIds" :options="employeeOptions" emit-value map-options multiple use-chips outlined dense :label="$tr('Комісія')" data-testid="disposalCommission" /></div>
          <div class="col-12 col-sm-3"><q-btn color="negative" icon="delete_sweep" :label="$tr('Скласти акт і списати')" :disable="!due.length" data-guide-id="disposal-act-btn" @click="createAct" /></div>
        </div>
        <q-table :data="due" :columns="dueColumns" row-key="cellId" dense flat bordered :loading="loading" :no-data-label="$tr('Зразків до утилізації немає')" data-guide-id="disposal-due-table" />
      </q-tab-panel>
      <q-tab-panel name="acts" class="q-pa-none q-pt-md">
        <q-table :data="acts" :columns="actColumns" row-key="id" dense flat bordered :no-data-label="$tr('Актів ще немає')" data-guide-id="disposal-acts-table">
          <template v-slot:body-cell-actions="p"><q-td :props="p" class="text-right">
            <q-btn v-if="p.row.status !== 'SIGNED' && (p.row.commission || []).length" flat dense size="sm" color="positive" icon="draw" :label="$tr('Підписати')" data-testid="disposalSign" @click="sign(p.row)" />
            <q-btn flat dense size="sm" color="primary" icon="print" :label="$tr('Друк')" data-guide-id="disposal-act-print" @click="print(p.row)" />
          </q-td></template>
        </q-table>
      </q-tab-panel>
      <q-tab-panel name="policies" class="q-pa-none q-pt-md">
        <q-btn color="primary" icon="add" :label="$tr('Нова політика')" class="q-mb-sm" data-guide-id="retention-add-btn" @click="openPolicy(null)" />
        <q-table :data="policies" :columns="policyColumns" row-key="id" dense flat bordered hide-bottom :no-data-label="$tr('Політик немає — діє типовий термін 180 діб')" data-guide-id="retention-table">
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <q-btn flat dense size="sm" icon="edit" @click="openPolicy(p.row)" />
              <q-btn flat dense size="sm" color="negative" icon="delete" @click="removePolicy(p.row)" />
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>
    </q-tab-panels>

    <q-dialog v-model="dialog" persistent>
      <q-card style="min-width: 440px">
        <q-card-section class="text-h6">{{ $tr('Політика зберігання') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="form.sectionId" :options="sectionOptions" emit-value map-options clearable outlined dense :label="$tr('Підрозділ')" :hint="$tr('Порожньо — для всіх')" data-guide-id="retention-section" />
          <q-select v-model="form.biomaterialTypeId" :options="biomaterialOptions" emit-value map-options clearable outlined dense :label="$tr('Біоматеріал')" :hint="$tr('Порожньо — для всіх')" />
          <q-input v-model.number="form.retentionDays" type="number" min="1" :suffix="$tr('діб')" outlined dense :label="$tr('Термін зберігання *')" data-guide-id="retention-days" />
          <q-input v-model="form.storageTemperature" outlined dense :label="$tr('Температура зберігання')" />
          <q-toggle v-model="form.isActive" :label="$tr('Активна')" />
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" :label="$tr('Зберегти')" data-guide-id="retention-save-btn" @click="savePolicy" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';

const fmt = v => (v ? new Date(v).toLocaleString('uk-UA') : '—');

export default {
  name: 'RetentionPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'due', dueDate: new Date().toISOString().slice(0, 10), dueSection: null, due: [], acts: [], policies: [], sections: [], biomaterials: [], employees: [], commissionIds: [],
      dialog: false, form: {}, formError: '',
      dueColumns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'cell', label: _tr('Комірка'), field: r => [r.rackCode, r.coordinate].filter(Boolean).join(' '), align: 'left' },
        { name: 'expiry', label: _tr('Строк до'), field: r => fmt(r.expiryAt), align: 'left' },
        { name: 'days', label: _tr('Термін, діб'), field: 'retentionDays', align: 'right' }
      ],
      actColumns: [
        { name: 'number', label: _tr('№ акта'), field: 'number', align: 'left' },
        { name: 'at', label: _tr('Дата'), field: r => fmt(r.createdOn || r.actDate), align: 'left' },
        { name: 'count', label: _tr('Зразків'), field: 'itemsCount', align: 'right' },
        { name: 'method', label: _tr('Спосіб'), field: 'method', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: r => (r.status === 'SIGNED' ? _tr('Підписано') : _tr('Складено') + ' (' + (r.commission || []).filter(c => c.signedAt).length + '/' + (r.commission || []).length + ')'), align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ],
      policyColumns: [
        { name: 'section', label: _tr('Підрозділ'), field: r => r.sectionName || _tr('Усі'), align: 'left' },
        { name: 'bio', label: _tr('Біоматеріал'), field: r => r.biomaterialName || _tr('Усі'), align: 'left' },
        { name: 'days', label: _tr('Термін, діб'), field: 'retentionDays', align: 'right' },
        { name: 'temp', label: _tr('Температура'), field: 'storageTemperature', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  computed: {
    employeeOptions () { return this.employees.map(e => ({ value: e.id, label: e.fullName })); },
    sectionOptions () { return this.sections.map(s => ({ value: s.id, label: s.name })); },
    biomaterialOptions () { return this.biomaterials.map(b => ({ value: b.id, label: b.name })); }
  },
  created () { this.load(); },
  methods: {
    async load () {
      const [policies, acts, sections, bio, emps] = await Promise.all([
        this.callApi(() => this.$api.retentionPolicies()), this.callApi(() => this.$api.disposalActs(), { silent: true }),
        this.callApi(() => this.$api.sections(), { silent: true }), this.callApi(() => this.$api.dictList('biomaterials'), { silent: true }),
        this.callApi(() => this.$api.getEmployees(), { silent: true })
      ]);
      this.employees = this.asList(emps);
      this.policies = this.asList(policies); this.acts = this.asList(acts); this.sections = this.asList(sections); this.biomaterials = this.asList(bio);
      await this.loadDue();
    },
    async loadDue () {
      const r = await this.callApi(() => this.$api.disposalDue({ date: this.dueDate, sectionId: this.dueSection }));
      this.due = this.asList(r);
    },
    createAct () {
      this.$q.dialog({ title: _tr('Скласти акт утилізації?'), message: _tr('Буде списано зразків: {0}. Дію неможливо скасувати.', [this.due.length]), cancel: true, ok: { label: _tr('Списати'), color: 'negative' } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.createDisposalAct({ asOf: this.dueDate, sectionId: this.dueSection, commissionEmployeeIds: this.commissionIds.length ? this.commissionIds : undefined }), { success: _tr('Акт складено') });
          if (r) { await this.load(); this.print(r); this.tab = 'acts'; }
        });
    },
    async sign (act) {
      const r = await this.callApi(() => this.$api.signDisposalAct(act.id), { success: _tr('Акт підписано') });
      if (r) await this.load();
    },
    print (act) { window.open(this.$api.disposalActHtmlUrl(act.id), '_blank'); },
    openPolicy (row) {
      this.formError = '';
      this.form = row ? { ...row } : { id: null, sectionId: null, biomaterialTypeId: null, retentionDays: 180, storageTemperature: '', isActive: true };
      this.dialog = true;
    },
    async savePolicy () {
      const body = { ...this.form }; const id = body.id; delete body.id;
      try {
        await this.$api.saveRetentionPolicy(id, body);
        this.$q.notify({ type: 'positive', message: _tr('Політику збережено') }); this.dialog = false; await this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Помилка збереження'); }
    },
    removePolicy (row) {
      this.$q.dialog({ title: _tr('Видалити політику?'), cancel: true, ok: { label: _tr('Видалити'), color: 'negative' } })
        .onOk(async () => { const r = await this.callApi(() => this.$api.deleteRetentionPolicy(row.id), { success: _tr('Політику видалено') }); if (r !== undefined) await this.load(); });
    }
  }
};
</script>
