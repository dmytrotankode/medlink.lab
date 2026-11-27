<template>
  <!-- CITO КДЛ наживо (FR-REG-004): відкриті CITO-замовлення, строк видачі, залишок часу, поступ показників -->
  <div data-testid="citoLivePage">
    <page-header title="CITO наживо" icon="fas fa-bolt" :subtitle="`Термінові замовлення КДЛ: строк видачі ${data.slaMinutes || 45} хв від замовлення, прострочені — першими`" :breadcrumbs="[{ label: 'CITO наживо' }]">
      <span class="text-caption text-grey-7 q-mr-sm">Оновлено {{ updatedLabel }} · кожні 30 с</span>
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" @click="load" />
    </page-header>
    <div class="row q-gutter-sm q-mb-sm">
      <q-chip square color="orange-1" text-color="orange-10" icon="bolt">Відкриті: <b class="q-ml-xs">{{ data.open || 0 }}</b></q-chip>
      <q-chip square :color="data.overdue ? 'red-1' : 'grey-2'" :text-color="data.overdue ? 'red-9' : 'grey-8'" icon="alarm">Прострочені: <b class="q-ml-xs" data-testid="citoOverdueCount">{{ data.overdue || 0 }}</b></q-chip>
    </div>
    <q-table :data="data.items || []" :columns="columns" row-key="orderId" dense flat bordered :pagination="{ rowsPerPage: 0 }" hide-pagination no-data-label="Відкритих CITO-замовлень немає" :loading="loading">
      <template v-slot:body-cell-orderNumber="props">
        <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary mono">{{ props.row.orderNumber }}</router-link></q-td>
      </template>
      <template v-slot:body-cell-due="props">
        <q-td :props="props"><cito-countdown :due-at="props.row.dueAt" :overdue="props.row.overdue" /></q-td>
      </template>
      <template v-slot:body-cell-progress="props">
        <q-td :props="props">{{ props.row.resulted }}/{{ props.row.tests }} з результатом · {{ props.row.verified }} верифіковано</q-td>
      </template>
      <template v-slot:body-cell-breachedAt="props">
        <q-td :props="props"><span v-if="props.row.breachedAt" class="text-negative">завідувача повідомлено {{ fmt(props.row.breachedAt) }}</span></q-td>
      </template>
    </q-table>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import CitoCountdown from '../../components/cito/CitoCountdown.vue';
import { formatDateTime } from '../../utils/format';

export default {
  name: 'CitoLivePage',
  components: { CitoCountdown },
  mixins: [apiMixin],
  data () {
    return {
      data: {},
      timer: null,
      columns: [
        { name: 'orderNumber', label: 'Замовлення', field: 'orderNumber', align: 'left' },
        { name: 'patientName', label: 'Пацієнт', field: 'patientName', align: 'left' },
        { name: 'orderDatetime', label: 'Замовлено', field: 'orderDatetime', align: 'left', format: v => formatDateTime(v) },
        { name: 'statusLabel', label: 'Стан', field: 'statusLabel', align: 'left' },
        { name: 'due', label: 'Строк', field: 'dueAt', align: 'left' },
        { name: 'progress', label: 'Показники', field: 'tests', align: 'left' },
        { name: 'breachedAt', label: 'Ескалація', field: 'breachedAt', align: 'left' }
      ]
    };
  },
  computed: {
    updatedLabel () { return this.data.now ? formatDateTime(this.data.now) : '—'; }
  },
  created () { this.load(); },
  beforeDestroy () { clearTimeout(this.timer); },
  methods: {
    fmt (v) { return formatDateTime(v); },
    async load () {
      clearTimeout(this.timer);
      const res = await this.callApi(() => this.$api.citoSla(), { silent: true });
      if (res) this.data = res;
      this.timer = setTimeout(() => this.load(), 30000);
    }
  }
};
</script>
