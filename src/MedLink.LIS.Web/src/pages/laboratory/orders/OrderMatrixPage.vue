<template>
  <div data-guide-id="ordermatrix-order-matrix-page" class="order-matrix-page" data-testid="orderMatrixPage">
    <page-header :title="$tr('Матриця призначень')" icon="fas fa-th" :subtitle="$tr('Швидке призначення лікарем / медсестрою: оберіть пацієнта, позначте послуги та показники по підрозділах, створіть замовлення')" :breadcrumbs="[{ label: $tr('Матриця призначень') }]">
      <q-toggle v-model="isUrgentCito" color="deep-orange-5" keep-color label="CITO" />
    </page-header>

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-6"><patient-select data-guide-id="ordermatrix-mx-patient" v-model="patient" :allow-create="false" /></div>
      <div class="col-6 col-md-3"><q-select data-testid="mxDoctor" v-model="doctorId" dense outlined clearable :label="$tr('Лікар-замовник')" :options="doctorOptions" emit-value map-options /></div>
      <div class="col-6 col-md-3"><q-select data-guide-id="ordermatrix-mx-dept" v-model="departmentId" dense outlined clearable :label="$tr('Відділення')" :options="departmentOptions" emit-value map-options /></div>
    </div>

    <order-matrix v-model="selection" height="48vh">
      <template v-slot:actions>
        <q-input data-guide-id="ordermatrix-mx-notes" v-model="clinicalNotes" dense outlined autogrow :label="$tr('Клінічні дані / коментар')" class="q-mt-sm" />
        <q-btn color="primary" icon="save" :label="$tr('Створити замовлення')" class="full-width q-mt-sm" :loading="saving" :disable="!canSubmit" data-testid="matrixSubmit" @click="submit" />
        <div v-if="error" class="text-negative text-caption q-mt-xs">{{ error }}</div>
      </template>
    </order-matrix>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { notifyOrderWarnings } from '../../../utils/orderWarnings';
import OrderMatrix from '../../../components/orders/OrderMatrix.vue';
import PatientSelect from '../../../components/common/PatientSelect.vue';

export default {
  name: 'OrderMatrixPage',
  components: { OrderMatrix, PatientSelect },
  data () { return { patient: null, doctorId: null, departmentId: null, isUrgentCito: false, clinicalNotes: '', selection: { profileIds: [], testIds: [] }, saving: false, error: '' }; },
  computed: {
    doctorOptions () { return this.$store.getters['dictionaries/items']('employees').map(e => ({ value: e.id, label: e.fullName || e.name })); },
    departmentOptions () { return this.$store.getters['dictionaries/options']('departments'); },
    canSubmit () { return !!this.patient && (this.selection.profileIds.length || this.selection.testIds.length) && !this.saving; }
  },
  created () { this.$store.dispatch('dictionaries/loadMany', ['employees', 'departments']); },
  methods: {
    async submit () {
      this.saving = true; this.error = '';
      try {
        const order = await this.$api.createOrder({ patientId: this.patient.id, doctorId: this.doctorId, departmentId: this.departmentId, isUrgentCito: this.isUrgentCito, clinicalNotes: this.clinicalNotes || null, profileIds: this.selection.profileIds, testIds: this.selection.testIds });
        this.$q.notify({ type: 'positive', message: _tr('Замовлення {0} створено', [order.orderNumber || '']) });
        notifyOrderWarnings(this.$q, order);
        this.$router.push({ name: 'lab-order-card', params: { id: order.id }, query: { labels: 1 } });
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося створити замовлення'); } finally { this.saving = false; }
    }
  }
};
</script>
