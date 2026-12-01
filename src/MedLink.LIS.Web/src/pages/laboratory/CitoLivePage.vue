<template>
  <!-- CITO КДЛ наживо (FR-REG-004): відкриті CITO-замовлення, строк видачі, залишок часу, поступ показників -->
  <div data-testid="citoLivePage">
    <page-header :title="$tr('CITO наживо')" icon="fas fa-bolt" :subtitle="$tr('Термінові замовлення КДЛ: строк видачі {0} хв від замовлення, прострочені — першими', [data.slaMinutes || 45])" :breadcrumbs="[{ label: $tr('CITO наживо') }]">
      <span class="text-caption text-grey-7 q-mr-sm">{{ $tr('Оновлено {0} · кожні 30 с', [updatedLabel]) }}</span>
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="cito-refresh" @click="load" />
    </page-header>
    <q-tabs v-model="tab" dense align="left" no-caps class="text-grey-8 q-mb-sm" active-color="primary" indicator-color="primary">
      <q-tab name="live" :label="$t('Cito.Tabs.Live')" />
      <q-tab name="breaches" :label="$t('Cito.Tabs.Breaches')" data-testid="citoTabBreaches" />
      <q-tab name="rules" :label="$t('Cito.Tabs.Rules')" data-testid="citoTabRules" />
    </q-tabs>
    <cito-sla-breaches v-if="tab === 'breaches'" />
    <cito-sla-rules v-else-if="tab === 'rules'" />
    <template v-else>
    <div class="row q-gutter-sm q-mb-sm" data-guide-id="cito-summary">
      <q-chip square color="orange-1" text-color="orange-10" icon="bolt">{{ $tr('Відкриті:') }} <b class="q-ml-xs">{{ data.open || 0 }}</b></q-chip>
      <q-chip square :color="data.overdue ? 'red-1' : 'grey-2'" :text-color="data.overdue ? 'red-9' : 'grey-8'" icon="alarm">{{ $tr('Прострочені:') }} <b class="q-ml-xs" data-testid="citoOverdueCount">{{ data.overdue || 0 }}</b></q-chip>
    </div>
    <q-table :data="data.items || []" :columns="columns" row-key="orderId" data-guide-id="cito-table" dense flat bordered :pagination="{ rowsPerPage: 0 }" hide-pagination :no-data-label="$tr('Відкритих CITO-замовлень немає')" :loading="loading">
      <template v-slot:body-cell-orderNumber="props">
        <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary mono">{{ props.row.orderNumber }}</router-link></q-td>
      </template>
      <template v-slot:body-cell-due="props">
        <q-td :props="props"><cito-countdown :due-at="props.row.dueAt" :overdue="props.row.overdue" /> <span class="text-caption text-grey-7">{{ $t('Cito.Norm', { minutes: props.row.slaMinutes }) }}</span></q-td>
      </template>
      <template v-slot:body-cell-progress="props">
        <q-td :props="props">{{ $tr('{0}/{1} з результатом · {2} верифіковано', [props.row.resulted, props.row.tests, props.row.verified]) }}</q-td>
      </template>
      <template v-slot:body-cell-breachedAt="props">
        <q-td :props="props"><span v-if="props.row.breachedAt" class="text-negative">{{ $tr('завідувача повідомлено {0}', [fmt(props.row.breachedAt)]) }}</span></q-td>
      </template>
    </q-table>
    </template>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import CitoCountdown from '../../components/cito/CitoCountdown.vue';
import CitoSlaBreaches from '../../components/cito/CitoSlaBreaches.vue';
import CitoSlaRules from '../../components/cito/CitoSlaRules.vue';
import { formatDateTime } from '../../utils/format';

export default {
  name: 'CitoLivePage',
  components: { CitoCountdown, CitoSlaBreaches, CitoSlaRules },
  mixins: [apiMixin],
  data () {
    return {
      data: {},
      tab: 'live',
      timer: null,
      columns: [
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'patientName', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'orderDatetime', label: _tr('Замовлено'), field: 'orderDatetime', align: 'left', format: v => formatDateTime(v) },
        { name: 'statusLabel', label: _tr('Стан'), field: 'statusLabel', align: 'left' },
        { name: 'due', label: _tr('Строк'), field: 'dueAt', align: 'left' },
        { name: 'progress', label: _tr('Показники'), field: 'tests', align: 'left' },
        { name: 'breachedAt', label: _tr('Ескалація'), field: 'breachedAt', align: 'left' }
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
