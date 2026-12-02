<template>
  <span class="inline-block">
    <q-btn :flat="flat" :dense="dense" :round="round" :size="size" color="negative" icon="phone_in_talk" :label="label" :loading="loading" :disable="disable" :data-testid="testid" data-guide-id="duty-call-btn" @click="open">
      <q-tooltip>{{ $tr('Зателефонувати черговому лікарю') }}</q-tooltip>
      <q-menu v-model="menu" anchor="bottom right" self="top right" @click.stop>
        <div class="q-pa-md" style="min-width: 280px" data-testid="dutyCallMenu">
          <template v-if="duty && duty.onDuty">
            <div class="text-caption text-grey-7">{{ duty.departmentName ? $tr('Черговий лікар · {0}', [duty.departmentName]) : $tr('Черговий лікар') }}</div>
            <div class="text-subtitle2 text-weight-bold" data-testid="dutyCallName">{{ duty.onDuty.fullName }}</div>
            <div class="text-body2" data-testid="dutyCallPhone">{{ duty.onDuty.phone || '—' }}</div>
            <div v-if="started" class="text-caption text-grey-7 q-mt-xs" data-testid="dutyCallStarted">{{ $tr('Дзвінок розпочато {0}', [_f('datetime')(started)]) }}</div>
            <div class="row q-gutter-xs q-mt-sm">
              <q-btn type="a" :href="telUri" unelevated color="negative" icon="call" :label="$tr('Зателефонувати')" :disable="!duty.onDuty.phone" data-testid="dutyCallTel" @click="dial('TEL')" />
              <q-btn v-if="!mobile" outline color="negative" icon="dialpad" :label="$tr('Через АТС')" :disable="!duty.onDuty.phone" :loading="dialing" data-testid="dutyCallPbx" @click="dial('PBX')" />
            </div>
          </template>
          <div v-else-if="duty" class="text-grey-7" data-testid="dutyCallNone">{{ $tr('Чергового лікаря відділення не визначено') }}</div>
        </div>
      </q-menu>
    </q-btn>
  </span>
</template>

<script>
import { tr as _tr } from '@/i18n';

export default {
  name: 'DutyCallButton',
  props: {
    resultId: { type: String, default: null },
    orderId: { type: String, default: null },
    label: { type: String, default: '' },
    flat: { type: Boolean, default: true },
    dense: { type: Boolean, default: true },
    round: { type: Boolean, default: true },
    size: { type: String, default: 'sm' },
    disable: Boolean,
    testid: { type: String, default: 'dutyCallButton' }
  },
  data () { return { menu: false, loading: false, dialing: false, duty: null, started: null }; },
  computed: {
    mobile () { return !!(this.$q.platform.is.mobile || this.$q.platform.is.ipad); },
    telUri () { const p = this.duty && this.duty.onDuty && this.duty.onDuty.phone; return p ? 'tel:' + String(p).replace(/[^\d+]/g, '') : undefined; }
  },
  methods: {
    async open () {
      this.started = null;
      this.loading = true;
      try { this.duty = await this.$api.dutyCurrent({ resultId: this.resultId, orderId: this.orderId }); } catch (e) { this.duty = null; this.menu = false; this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося визначити чергового лікаря') }); } finally { this.loading = false; }
    },
    async dial (method) {
      const d = this.duty.onDuty;
      this.dialing = true;
      try {
        const res = await this.$api.dialDuty({ resultId: this.resultId, orderId: this.orderId, employeeId: d.employeeId, name: d.fullName, phone: d.phone, method });
        this.started = res.startedAt;
        if (method === 'PBX') this.$q.notify({ type: res.error ? 'warning' : 'positive', message: res.error || _tr('Дзвінок через АТС розпочато') });
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося записати початок дзвінка') }); } finally { this.dialing = false; }
    }
  }
};
</script>
