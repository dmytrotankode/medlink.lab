<template>
  <q-table :data="items" :columns="columns" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" row-key="id" :no-data-label="$t('Results.History.Empty')" data-testid="resultHistoryTable">
    <template v-slot:body-cell-value="props">
      <q-td :props="props">
        <div>{{ valueOf(props.row) }}</div>
        <div v-if="props.row.instrumentValue" class="text-caption text-grey-7">{{ $t('Results.History.InstrumentWas', { value: dec(props.row.instrumentValue) }) }}</div>
      </q-td>
    </template>
    <template v-slot:body-cell-reason="props">
      <q-td :props="props">
        <div>{{ props.row.reasonName || '' }}</div>
        <div v-if="props.row.reasonText" class="text-caption text-grey-7">{{ props.row.reasonText }}</div>
      </q-td>
    </template>
    <template v-slot:body-cell-at="props"><q-td :props="props">{{ props.row.at | datetime }}</q-td></template>
  </q-table>
</template>

<script>
import { formatNumber } from '../../utils/format';

/** Історія показника: Хто / Дія / Значення / Причина / Джерело — один компонент для робочого місця й картки замовлення. */
export default {
  name: 'ResultHistoryTable',
  props: { items: { type: Array, default: () => [] } },
  computed: {
    columns () {
      return [
        { name: 'actorName', label: this.$t('Results.History.Who'), field: r => r.actorName || '—', align: 'left' },
        { name: 'actionLabel', label: this.$t('Results.History.Action'), field: 'actionLabel', align: 'left' },
        { name: 'value', label: this.$t('Results.History.Value'), align: 'right' },
        { name: 'flag', label: this.$t('Results.History.Flag'), field: 'flag', align: 'left' },
        { name: 'reason', label: this.$t('Results.History.Reason'), align: 'left' },
        { name: 'sourceLabel', label: this.$t('Results.History.Source'), field: r => r.sourceLabel || '', align: 'left' },
        { name: 'at', label: this.$t('Results.History.When'), align: 'left' },
        { name: 'comment', label: this.$t('Results.History.Comment'), field: r => r.comment || '', align: 'left' }
      ];
    }
  },
  methods: {
    dec (v) { return String(v).replace('.', ','); },
    valueOf (r) {
      if (r.numericValue !== null && r.numericValue !== undefined) return formatNumber(r.numericValue);
      return r.stringValue || '—';
    }
  }
};
</script>
