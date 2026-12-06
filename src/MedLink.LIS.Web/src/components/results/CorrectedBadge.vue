<template>
  <q-badge outline color="deep-orange-7" class="q-ml-xs" :label="label" data-testid="badge-corrected">
    <q-tooltip>{{ $t('Results.Corrected.Tooltip') }}</q-tooltip>
  </q-badge>
</template>

<script>
/** Позначка «✎ виправлено · прилад: 11,4» біля значення, яке працівник змінив замість значення приладу (B4). */
export default {
  name: 'CorrectedBadge',
  props: { instrumentValue: { type: [String, Number], default: null } },
  computed: {
    label () {
      const v = this.instrumentValue;
      const text = v === null || v === undefined || v === ''
        ? this.$t('Results.Corrected.MarkerNoValue')
        : this.$t('Results.Corrected.Marker', { value: String(v).replace('.', ',') });
      return '✎ ' + text;
    }
  }
};
</script>
