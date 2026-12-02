<template>
  <div class="flex flex-center" style="min-height: 100vh; background: #f5f5f5">
    <div class="medlink-card q-pa-lg text-center" style="max-width: 480px; width: 100%" data-testid="criticalAckPage">
      <div class="brand-gradient-line q-mb-md" />
      <q-icon name="priority_high" color="negative" size="40px" />
      <div class="text-h6 text-weight-bold q-mt-sm">{{ $t('CriticalAck.Title') }}</div>
      <div v-if="loading" class="q-pa-lg"><q-spinner color="primary" size="36px" /></div>
      <div v-else-if="info" class="q-mt-md">
        <q-markup-table dense flat class="text-left">
          <tbody>
            <tr><td class="text-grey-7">{{ $t('CriticalAck.Order') }}</td><td class="text-weight-bold">{{ info.orderNumber }}</td></tr>
            <tr><td class="text-grey-7">{{ $t('CriticalAck.Test') }}</td><td>{{ info.testName }}</td></tr>
            <tr v-if="info.value"><td class="text-grey-7">{{ $t('CriticalAck.Value') }}</td><td class="text-weight-bold text-negative" data-testid="criticalAckValue">{{ info.value }} {{ info.unit || '' }}</td></tr>
            <tr><td class="text-grey-7">{{ $t('CriticalAck.Detected') }}</td><td>{{ (info.resultAt || info.detectedAt) | datetime }}</td></tr>
          </tbody>
        </q-markup-table>
        <div v-if="info.acknowledged" class="q-mt-md text-positive text-weight-bold" data-testid="criticalAckDone">
          <q-icon name="check_circle" size="28px" /> {{ $t('CriticalAck.Done') }}
          <div class="text-caption text-grey-7">{{ info.acknowledgedAt | datetime }}</div>
        </div>
        <q-btn v-else color="primary" size="lg" class="full-width q-mt-md" :label="$t('CriticalAck.Confirm')" :loading="busy" data-testid="criticalAckConfirm" @click="confirm" />
      </div>
      <div v-else class="q-mt-md text-negative">{{ error }}</div>
    </div>
  </div>
</template>

<script>
export default {
  name: 'CriticalAck',
  props: { id: { type: String, required: true } },
  data () { return { info: null, loading: true, busy: false, error: '' }; },
  computed: { token () { return this.$route.query.t || ''; } },
  created () { this.load(); },
  methods: {
    failure (e) {
      const d = e && e.response && e.response.data;
      return (d && (d.detail || d.title)) || this.$t('CriticalAck.Invalid');
    },
    async load () {
      this.loading = true;
      try { this.info = await this.$api.criticalAckInfo(this.id, this.token); } catch (e) { this.error = this.failure(e); } finally { this.loading = false; }
    },
    async confirm () {
      this.busy = true;
      try { this.info = await this.$api.criticalAckConfirm(this.id, this.token); } catch (e) { this.error = this.failure(e); this.info = null; } finally { this.busy = false; }
    }
  }
};
</script>
