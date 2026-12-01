<template>
  <div class="preanalytics-setup-page" data-testid="preanalyticsSetupPage">
    <page-header :title="$tr('Пункти забору')" icon="fas fa-clipboard-check" :breadcrumbs="[{ label: $tr('Преаналітика: довідники') }]">
      <q-btn v-if="isAdmin" unelevated dense color="primary" icon="add" :label="$tr('Новий пункт')" data-testid="pointCreate" @click="newPoint" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <div class="q-mt-sm">
        <div class="medlink-card">
          <q-table :data="points" :columns="pointColumns" row-key="divisionId" data-guide-id="points-table" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Пунктів забору немає')" data-testid="pointsTable">
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-toggle :value="props.row.isActive" dense :disable="!isAdmin" :aria-label="$tr('Активний')" data-testid="pointActive" @input="v => setActive(props.row, v)" /><q-btn flat dense round size="sm" icon="edit" color="primary" :aria-label="$tr('Редагувати профіль')" :disable="!isAdmin" data-guide-id="point-edit" @click="editPoint(props.row)" /></q-td></template>
          </q-table>
        </div>
    </div>

    <q-dialog v-model="pointDialog" persistent>
      <q-card style="min-width: 420px" data-testid="pointDialog">
        <q-card-section class="text-subtitle1">{{ pointForm.divisionId ? $tr('Профіль пункту «{0}»', [pointForm.name]) : $tr('Новий пункт забору') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <template v-if="!pointForm.divisionId">
            <q-input v-model="pointForm.code" dense outlined :label="$tr('Код *')" data-testid="pointCode" />
            <q-input v-model="pointForm.name" dense outlined :label="$tr('Назва *')" data-testid="pointName" />
            <q-input v-model="pointForm.phone" dense outlined :label="$tr('Телефон')" />
          </template>
          <q-input v-model="pointForm.address" dense outlined :label="$tr('Адреса')" data-guide-id="point-address" />
          <q-input v-model="pointForm.workSchedule" dense outlined :label="$tr('Графік роботи')" data-guide-id="point-schedule" />
          <q-select v-model="pointForm.responsibleNurseId" :options="employeeOptions" emit-value map-options clearable dense outlined :label="$tr('Відповідальна медсестра')" data-guide-id="point-nurse" />
          <q-select v-model="pointForm.courierRouteId" :options="routeOptions" emit-value map-options clearable dense outlined :label="$tr('Маршрут кур'єра')" data-testid="pointRoute" />
          <div class="text-caption text-grey-8">{{ $tr('Типовий набір тари') }}</div>
          <div v-for="(t, i) in pointForm.tubeSet" :key="i" class="row q-col-gutter-sm items-center">
            <div class="col-7"><q-select v-model="t.tubeTypeId" :options="tubeOptions" emit-value map-options dense outlined :label="$tr('Тара')" /></div>
            <div class="col-3"><q-input v-model.number="t.quantity" type="number" min="1" dense outlined :label="$tr('К-сть')" /></div>
            <div class="col-2 text-right"><q-btn flat dense round icon="close" :aria-label="$tr('Прибрати')" @click="pointForm.tubeSet.splice(i, 1)" /></div>
          </div>
          <q-btn flat dense color="primary" icon="add" :label="$tr('Додати тару')" data-testid="pointTubeAdd" @click="pointForm.tubeSet.push({ tubeTypeId: null, quantity: 50 })" />
          <q-input v-model="pointForm.notes" dense outlined type="textarea" autogrow :label="$tr('Примітки')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" @click="pointDialog = false" /><q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" data-guide-id="point-save" @click="savePoint" /></q-card-actions>
      </q-card>
    </q-dialog>

  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';

export default {
  name: 'PreanalyticsSetupPage',
  mixins: [apiMixin],
  data () {
    return {
      points: [], employees: [], routes: [], saving: false,
      pointDialog: false, pointForm: {},
      pointColumns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
        { name: 'name', label: _tr('Пункт'), field: 'name', align: 'left' },
        { name: 'address', label: _tr('Адреса'), field: r => r.address || '—', align: 'left' },
        { name: 'workSchedule', label: _tr('Графік'), field: r => r.workSchedule || '—', align: 'left' },
        { name: 'nurse', label: _tr('Медсестра'), field: r => r.responsibleNurseName || '—', align: 'left' },
        { name: 'route', label: _tr('Маршрут'), field: r => r.courierRouteName || '—', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    isAdmin () { return allows(this.$store.state.context.rights, 'CollectionPointEdit'); },
    routeOptions () { return this.routes.map(r => ({ label: r.name, value: r.id })); },
    tubeOptions () { return this.$store.getters['dictionaries/items']('tube-types').map(t => ({ label: t.name, value: t.id })); },
    employeeOptions () { return this.employees.map(e => ({ label: e.name || e.caption || e.id, value: e.id })); }
  },
  created () { this.reload(); },
  methods: {
    async reload () {
      this.points = (await this.callApi(() => this.$api.collectionPoints(true))) || [];
      const emp = await this.callApi(() => this.$api.getEmployees(), { silent: true, loading: false });
      this.employees = Array.isArray(emp) ? emp : (emp && emp.items) || [];
      this.routes = (await this.callApi(() => this.$api.getCourierRoutes(false), { silent: true, loading: false })) || [];
    },
    newPoint () { this.pointForm = { divisionId: null, code: '', name: '', phone: '', address: '', workSchedule: '', responsibleNurseId: null, courierRouteId: null, tubeSet: [], notes: '' }; this.pointDialog = true; },
    async setActive (row, v) {
      await this.callApi(() => this.$api.setCollectionPointActive(row.divisionId, v), { success: v ? _tr('Пункт активовано') : _tr('Пункт вимкнено'), loading: false });
      this.reload();
    },
    editPoint (row) { this.pointForm = { divisionId: row.divisionId, name: row.name, address: row.address, workSchedule: row.workSchedule, responsibleNurseId: row.responsibleNurseId, courierRouteId: row.courierRouteId, notes: row.notes, tubeSet: (row.defaultTubeSet || []).map(t => ({ tubeTypeId: t.tubeTypeId, quantity: t.quantity })) }; this.pointDialog = true; },
    async savePoint () {
      this.saving = true;
      try {
        const f = this.pointForm;
        const body = { address: f.address, workSchedule: f.workSchedule, responsibleNurseId: f.responsibleNurseId || '', courierRouteId: f.courierRouteId || '', defaultTubeSet: (f.tubeSet || []).filter(t => t.tubeTypeId), notes: f.notes };
        if (f.divisionId) await this.callApi(() => this.$api.saveCollectionPoint(f.divisionId, body), { success: _tr('Профіль збережено'), loading: false });
        else {
          if (!f.code || !f.name) { this.$q.notify({ type: 'warning', message: _tr('Вкажіть код і назву пункту') }); return; }
          const created = await this.callApi(() => this.$api.createCollectionPoint({ ...body, code: f.code, name: f.name, phone: f.phone }), { success: _tr('Пункт створено'), loading: false });
          if (!created) return;
        }
        this.pointDialog = false;
      } finally { this.saving = false; }
      this.reload();
    }
  }
};
</script>
