<template>
  <div class="preanalytics-setup-page" data-testid="preanalyticsSetupPage">
    <page-header title="Пункти забору" icon="fas fa-clipboard-check" subtitle="Профілі пунктів забору: адреса, графік, відповідальна медсестра" :breadcrumbs="[{ label: 'Преаналітика: довідники' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" @click="reload" />
    </page-header>

    <div class="q-mt-sm">
        <div class="medlink-card">
          <q-table :data="points" :columns="pointColumns" row-key="divisionId" dense flat :pagination="{ rowsPerPage: 25 }" no-data-label="Пунктів забору немає" data-testid="pointsTable">
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn flat dense round size="sm" icon="edit" color="primary" aria-label="Редагувати профіль" :disable="!isAdmin" data-guide-id="point-edit" @click="editPoint(props.row)" /></q-td></template>
          </q-table>
        </div>
    </div>

    <q-dialog v-model="pointDialog" persistent>
      <q-card style="min-width: 420px" data-testid="pointDialog">
        <q-card-section class="text-subtitle1">{{ `Профіль пункту «${pointForm.name}»` }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="pointForm.address" dense outlined label="Адреса" data-guide-id="point-address" />
          <q-input v-model="pointForm.workSchedule" dense outlined label="Графік роботи" data-guide-id="point-schedule" />
          <q-select v-model="pointForm.responsibleNurseId" :options="employeeOptions" emit-value map-options clearable dense outlined label="Відповідальна медсестра" data-guide-id="point-nurse" />
          <q-input v-model="pointForm.notes" dense outlined type="textarea" autogrow label="Примітки" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" @click="pointDialog = false" /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" data-guide-id="point-save" @click="savePoint" /></q-card-actions>
      </q-card>
    </q-dialog>

  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';

export default {
  name: 'PreanalyticsSetupPage',
  mixins: [apiMixin],
  data () {
    return {
      points: [], employees: [], saving: false,
      pointDialog: false, pointForm: {},
      pointColumns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left', sortable: true },
        { name: 'name', label: 'Пункт', field: 'name', align: 'left' },
        { name: 'address', label: 'Адреса', field: r => r.address || '—', align: 'left' },
        { name: 'workSchedule', label: 'Графік', field: r => r.workSchedule || '—', align: 'left' },
        { name: 'nurse', label: 'Медсестра', field: r => r.responsibleNurseName || '—', align: 'left' },
        { name: 'route', label: 'Маршрут', field: r => r.courierRouteName || '—', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    isAdmin () { return allows(this.$store.state.context.rights, 'CollectionPointEdit'); },
    employeeOptions () { return this.employees.map(e => ({ label: e.name || e.caption || e.id, value: e.id })); }
  },
  created () { this.reload(); },
  methods: {
    async reload () {
      this.points = (await this.callApi(() => this.$api.collectionPoints(true))) || [];
      const emp = await this.callApi(() => this.$api.getEmployees(), { silent: true, loading: false });
      this.employees = Array.isArray(emp) ? emp : (emp && emp.items) || [];
    },
    editPoint (row) { this.pointForm = { divisionId: row.divisionId, name: row.name, address: row.address, workSchedule: row.workSchedule, responsibleNurseId: row.responsibleNurseId, courierRouteId: row.courierRouteId, notes: row.notes }; this.pointDialog = true; },
    async savePoint () {
      this.saving = true;
      try {
        const f = this.pointForm;
        await this.callApi(() => this.$api.saveCollectionPoint(f.divisionId, { address: f.address, workSchedule: f.workSchedule, responsibleNurseId: f.responsibleNurseId || '', courierRouteId: f.courierRouteId || '', notes: f.notes }), { success: 'Профіль збережено', loading: false });
        this.pointDialog = false;
      } finally { this.saving = false; }
      this.reload();
    }
  }
};
</script>
