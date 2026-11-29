<template>
  <div class="loading-block text-center q-pa-lg text-grey-6" data-testid="loadingBlock">
    <q-spinner color="primary" size="32px" />
    <div class="text-caption q-mt-xs">{{ resolvedText }}</div>
  </div>
</template>

<script>
export default {
  name: 'LoadingBlock',
  props: { text: { type: String, default: '' } },
  computed: {
    resolvedText () { return this.text ? this.$tr(this.text) : this.$t('Common.Loading'); }
  }
};
</script>
