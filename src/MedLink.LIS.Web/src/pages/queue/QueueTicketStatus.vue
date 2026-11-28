<template>
  <div class="q-pa-lg text-center" data-testid="queueTicketStatus">
    <div class="text-h6 text-grey-8">{{ $tr('Мій талон') }}</div>
    <api-error-banner v-if="apiError" :message="apiError" @retry="load" />
    <template v-if="t">
      <div data-guide-id="queue-ticket-number-view" class="text-h2 text-weight-bold q-my-md" data-testid="queueTicketNumber">{{ t.number }}</div>
      <div class="text-subtitle1">{{ t.serviceName }}</div>
      <q-chip :color="t.status === 'CALLED' ? 'positive' : 'blue-1'" :text-color="t.status === 'CALLED' ? 'white' : 'primary'" class="text-subtitle1 q-mt-md">{{ t.statusLabel }}</q-chip>
      <div v-if="t.status === 'CALLED'" class="text-h5 q-mt-md">{{ $tr('Проходьте:') }} <b>{{ t.roomName }}</b></div>
      <div v-else-if="t.status === 'WAITING'" class="q-mt-md">{{ $tr('Попереду:') }} <b>{{ t.ahead }}</b></div>
    </template>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';

export default {
  name: 'QueueTicketStatus',
  mixins: [apiMixin],
  props: { code: { type: String, required: true } },
  data () { return { t: null }; },
  created () { this.load(); this.timer = setInterval(() => this.load(true), 10000); },
  beforeDestroy () { clearInterval(this.timer); },
  methods: {
    async load (silent) {
      const r = await this.callApi(() => this.$api.queuePublicTicket(this.code), { silent: !!silent, loading: !silent });
      if (r) this.t = r;
    }
  }
};
</script>
