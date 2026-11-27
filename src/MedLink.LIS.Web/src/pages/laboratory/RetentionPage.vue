<!--
  «Зберігання й утилізація зразків» (FR-GAP-050): політики зберігання за підрозділом і біоматеріалом (термін, температура),
  автоматичний список «до утилізації» на дату, акти утилізації з друком.
-->
<template>
  <div data-testid="retentionPage">
    <page-header title="Зберігання й утилізація зразків" icon="fas fa-dumpster" :breadcrumbs="[{ label: 'Біобанк' }, { label: 'Зберігання й утилізація' }]" />
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="retention-tabs">
      <q-tab name="due" icon="event_busy" label="До утилізації" data-guide-id="retention-tab-due" />
      <q-tab name="acts" icon="description" label="Акти утилізації" data-guide-id="retention-tab-acts" />
      <q-tab name="policies" icon="rule" label="Політики зберігання" data-guide-id="retention-tab-policies" />
    </q-tabs>
    <q-separator />
    <q-tab-panels v-model="tab" animated>
      <q-tab-panel name="due" class="q-pa-none q-pt-md">
        <div class="row q-col-gutter-sm items-end q-mb-sm">
          <div class="col-12 col-sm-3"><q-input v-model="dueDate" type="date" outlined dense label="Станом на дату" data-guide-id="disposal-date" @input="loadDue" /></div>
          <div class="col-12 col-sm-3"><q-select v-model="dueSection" :options="sectionOptions" emit-value map-options clearable outlined dense label="Підрозділ" @input="loadDue" /></div>
          <div class="col-12 col-sm-3"><q-btn color="negative" icon="delete_sweep" label="Скласти акт і списати" :disable="!due.length" data-guide-id="disposal-act-btn" @click="createAct" /></div>
        </div>
        <q-table :data="due" :columns="dueColumns" row-key="cellId" dense flat bordered :loading="loading" no-data-label="Зразків до утилізації немає" data-guide-id="disposal-due-table" />
      </q-tab-panel>
      <q-tab-panel name="acts" class="q-pa-none q-pt-md">
        <q-table :data="acts" :columns="actColumns" row-key="id" dense flat bordered no-data-label="Актів ще немає" data-guide-id="disposal-acts-table">
          <template v-slot:body-cell-actions="p"><q-td :props="p" class="text-right"><q-btn flat dense size="sm" color="primary" icon="print" label="Друк" data-guide-id="disposal-act-print" @click="print(p.row)" /></q-td></template>
        </q-table>
      </q-tab-panel>
      <q-tab-panel name="policies" class="q-pa-none q-pt-md">
        <q-btn color="primary" icon="add" label="Нова політика" class="q-mb-sm" data-guide-id="retention-add-btn" @click="openPolicy(null)" />
        <q-table :data="policies" :columns="policyColumns" row-key="id" dense flat bordered hide-bottom no-data-label="Політик немає — діє типовий термін 180 діб" data-guide-id="retention-table">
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
        <q-card-section class="text-h6">Політика зберігання</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="form.sectionId" :options="sectionOptions" emit-value map-options clearable outlined dense label="Підрозділ" hint="Порожньо — для всіх" data-guide-id="retention-section" />
          <q-select v-model="form.biomaterialTypeId" :options="biomaterialOptions" emit-value map-options clearable outlined dense label="Біоматеріал" hint="Порожньо — для всіх" />
          <q-input v-model.number="form.retentionDays" type="number" min="1" suffix="діб" outlined dense label="Термін зберігання *" data-guide-id="retention-days" />
          <q-input v-model="form.storageTemperature" outlined dense label="Температура зберігання" />
          <q-toggle v-model="form.isActive" label="Активна" />
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn color="primary" label="Зберегти" data-guide-id="retention-save-btn" @click="savePolicy" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';

const fmt = v => (v ? new Date(v).toLocaleString('uk-UA') : '—');

export default {
  name: 'RetentionPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'due', dueDate: new Date().toISOString().slice(0, 10), dueSection: null, due: [], acts: [], policies: [], sections: [], biomaterials: [],
      dialog: false, form: {}, formError: '',
      dueColumns: [
        { name: 'barcode', label: 'Штрихкод', field: 'barcode', align: 'left' },
        { name: 'cell', label: 'Комірка', field: r => [r.rackCode, r.coordinate].filter(Boolean).join(' '), align: 'left' },
        { name: 'expiry', label: 'Строк до', field: r => fmt(r.expiryAt), align: 'left' },
        { name: 'days', label: 'Термін, діб', field: 'retentionDays', align: 'right' }
      ],
      actColumns: [
        { name: 'number', label: '№ акта', field: 'number', align: 'left' },
        { name: 'at', label: 'Дата', field: r => fmt(r.createdOn || r.actDate), align: 'left' },
        { name: 'count', label: 'Зразків', field: 'itemsCount', align: 'right' },
        { name: 'method', label: 'Спосіб', field: 'method', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ],
      policyColumns: [
        { name: 'section', label: 'Підрозділ', field: r => r.sectionName || 'Усі', align: 'left' },
        { name: 'bio', label: 'Біоматеріал', field: r => r.biomaterialName || 'Усі', align: 'left' },
        { name: 'days', label: 'Термін, діб', field: 'retentionDays', align: 'right' },
        { name: 'temp', label: 'Температура', field: 'storageTemperature', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  computed: {
    sectionOptions () { return this.sections.map(s => ({ value: s.id, label: s.name })); },
    biomaterialOptions () { return this.biomaterials.map(b => ({ value: b.id, label: b.name })); }
  },
  created () { this.load(); },
  methods: {
    async load () {
      const [policies, acts, sections, bio] = await Promise.all([
        this.callApi(() => this.$api.retentionPolicies()), this.callApi(() => this.$api.disposalActs(), { silent: true }),
        this.callApi(() => this.$api.sections(), { silent: true }), this.callApi(() => this.$api.dictList('biomaterials'), { silent: true })
      ]);
      this.policies = this.asList(policies); this.acts = this.asList(acts); this.sections = this.asList(sections); this.biomaterials = this.asList(bio);
      await this.loadDue();
    },
    async loadDue () {
      const r = await this.callApi(() => this.$api.disposalDue({ date: this.dueDate, sectionId: this.dueSection }));
      this.due = this.asList(r);
    },
    createAct () {
      this.$q.dialog({ title: 'Скласти акт утилізації?', message: `Буде списано зразків: ${this.due.length}. Дію неможливо скасувати.`, cancel: true, ok: { label: 'Списати', color: 'negative' } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.createDisposalAct({ asOf: this.dueDate, sectionId: this.dueSection }), { success: 'Акт складено' });
          if (r) { await this.load(); this.print(r); this.tab = 'acts'; }
        });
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
        this.$q.notify({ type: 'positive', message: 'Політику збережено' }); this.dialog = false; await this.load();
      } catch (e) { this.formError = e.userMessage || 'Помилка збереження'; }
    },
    removePolicy (row) {
      this.$q.dialog({ title: 'Видалити політику?', cancel: true, ok: { label: 'Видалити', color: 'negative' } })
        .onOk(async () => { const r = await this.callApi(() => this.$api.deleteRetentionPolicy(row.id), { success: 'Політику видалено' }); if (r !== undefined) await this.load(); });
    }
  }
};
</script>
