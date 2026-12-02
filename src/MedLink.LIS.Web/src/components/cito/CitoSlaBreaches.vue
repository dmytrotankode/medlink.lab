<template>
  <div data-testid="citoSlaBreaches">
    <div class="row q-gutter-sm items-center q-mb-sm">
      <q-input v-model="from" type="date" dense outlined :label="$t('Cito.Breaches.From')" style="width: 170px" @change="load" />
      <q-input v-model="to" type="date" dense outlined :label="$t('Cito.Breaches.To')" style="width: 170px" @change="load" />
      <q-chip square color="grey-2">{{ $t('Cito.Breaches.Total', { count: data.total || 0 }) }}</q-chip>
      <q-chip square :color="data.breached ? 'red-1' : 'grey-2'" :text-color="data.breached ? 'red-9' : 'grey-8'">{{ $t('Cito.Breaches.Breached', { count: data.breached || 0 }) }}</q-chip>
      <q-chip v-if="data.withinPct !== null && data.withinPct !== undefined" square color="green-1" text-color="green-9">{{ $t('Cito.Breaches.Within', { pct: data.withinPct }) }}</q-chip>
    </div>
    <q-table :data="data.items || []" :columns="columns" row-key="orderId" dense flat bordered :pagination="{ rowsPerPage: 50 }" :loading="loading" :no-data-label="$t('Cito.Breaches.Empty')">
      <template v-slot:body-cell-orderNumber="props">
        <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary mono">{{ props.row.orderNumber }}</router-link></q-td>
      </template>
      <template v-slot:body-cell-lateMinutes="props">
        <q-td :props="props" class="text-negative text-weight-bold">{{ $t('Cito.Breaches.Late', { minutes: props.row.lateMinutes }) }}</q-td>
      </template>
    </q-table>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime } from '../../utils/format';

function isoDate (d) { return d.toISOString().slice(0, 10); }

export default {
  name: 'CitoSlaBreaches',
  mixins: [apiMixin],
  data () {
    const now = new Date();
    return { data: {}, from: isoDate(new Date(now.getTime() - 30 * 86400000)), to: isoDate(now) };
  },
  computed: {
    columns () {
      return [
        { name: 'orderNumber', label: this.$t('Cito.Breaches.Order'), field: 'orderNumber', align: 'left' },
        { name: 'patientName', label: this.$t('Cito.Breaches.Patient'), field: 'patientName', align: 'left' },
        { name: 'departmentName', label: this.$t('Cito.Breaches.Department'), field: 'departmentName', align: 'left' },
        { name: 'slaMinutes', label: this.$t('Cito.Breaches.Norm'), field: 'slaMinutes', align: 'right' },
        { name: 'dueAt', label: this.$t('Cito.Breaches.Due'), field: 'dueAt', align: 'left', format: v => formatDateTime(v) },
        { name: 'releasedAt', label: this.$t('Cito.Breaches.Released'), field: 'releasedAt', align: 'left', format: v => (v ? formatDateTime(v) : '—') },
        { name: 'lateMinutes', label: this.$t('Cito.Breaches.LateColumn'), field: 'lateMinutes', align: 'right' },
        { name: 'notifiedAt', label: this.$t('Cito.Breaches.Notified'), field: 'notifiedAt', align: 'left', format: v => (v ? formatDateTime(v) : '—') }
      ];
    }
  },
  created () { this.load(); },
  methods: {
    async load () {
      const res = await this.callApi(() => this.$api.citoSlaBreaches({ from: this.from, to: this.to }));
      if (res !== undefined) this.data = res || {};
    }
  }
};
</script>
