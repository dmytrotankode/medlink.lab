<template>
  <div class="queue-kiosk q-pa-lg" data-testid="queueKiosk">
    <div class="text-h4 text-weight-bold text-center q-mb-md">{{ $tr('Електронна черга') }}</div>
    <api-error-banner v-if="apiError" :message="apiError" @retry="load" />

    <div data-guide-id="queue-kiosk-ticket-view" v-if="ticket" class="kiosk-ticket text-center q-pa-lg q-mx-auto">
      <div class="text-subtitle1 text-grey-8">{{ ticket.serviceName }}</div>
      <div class="kiosk-number text-weight-bold" data-testid="queueKioskNumber">{{ ticket.number }}</div>
      <div v-if="ticket.priority !== 'NORMAL'" class="text-subtitle2 text-primary">{{ ticket.priorityLabel }}</div>
      <div class="q-mt-sm">{{ $tr('Попереду:') }} <b data-testid="queueKioskAhead">{{ ticket.ahead }}</b></div>
      <div class="q-mt-md" v-html="ticket.qrSvg" />
      <div class="text-caption text-grey-7">{{ $tr('Скануйте QR, щоб стежити за чергою з телефона. Слідкуйте за табло — номер і кабінет буде оголошено.') }}</div>
      <div class="row q-gutter-md justify-center q-mt-lg no-print">
        <q-btn data-guide-id="queue-kiosk-ticket-print" color="primary" size="lg" icon="print" :label="$tr('Друкувати талон')" @click="print" />
        <q-btn data-guide-id="queue-kiosk-ticket-done" outline color="primary" size="lg" icon="check" :label="$tr('Готово')" data-testid="queueKioskDone" @click="reset" />
      </div>
    </div>

    <div v-else class="q-mx-auto" style="max-width: 900px">
      <div class="text-h6 text-center q-mb-md">{{ $tr('Оберіть послугу') }}</div>
      <div data-guide-id="queue-kiosk-services-list" class="row q-col-gutter-md">
        <div v-for="s in services" :key="s.id" class="col-12 col-sm-6">
          <q-btn class="full-width kiosk-btn" :color="selected === s.code ? 'primary' : 'white'" :text-color="selected === s.code ? 'white' : 'primary'" size="xl" no-caps
                 :label="s.name" :data-testid="'queueKioskService-' + s.code" @click="selected = s.code" />
        </div>
        <div v-if="!loading && !services.length" class="col-12 text-center text-grey-7">{{ $tr('Послуги черги ще не налаштовано. Зверніться до реєстратури.') }}</div>
      </div>
      <div class="text-subtitle1 text-center q-mt-lg q-mb-sm">{{ $tr('Категорія') }}</div>
      <div class="row justify-center">
        <q-btn-toggle data-guide-id="queue-kiosk-priority-toggle" v-model="priority" :options="priorities" toggle-color="primary" size="lg" no-caps />
      </div>
      <div class="text-center q-mt-lg">
        <q-btn data-guide-id="queue-kiosk-take-btn" color="positive" size="xl" icon="confirmation_number" :label="$tr('Стати в чергу')" :disable="!selected" :loading="loading" data-testid="queueKioskTake" @click="take" />
      </div>
      <q-separator class="q-my-xl" />
      <div class="text-subtitle1 text-center">{{ $tr('Я записаний заздалегідь') }}</div>
      <div class="row justify-center q-gutter-sm q-mt-sm">
        <q-input data-guide-id="queue-kiosk-checkin-input" v-model="checkInCode" outlined :label="$tr('Код запису (6 цифр)')" mask="######" style="width: 220px" data-testid="queueKioskCheckInCode" />
        <q-btn data-guide-id="queue-kiosk-checkin-btn" color="primary" outline size="lg" :label="$tr('Підтвердити')" :disable="!checkInCode || checkInCode.length < 6" data-testid="queueKioskCheckIn" @click="checkIn" />
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';

export default {
  name: 'QueueKiosk',
  mixins: [apiMixin],
  props: { tenantId: { type: String, required: true } },
  data () {
    return {
      services: [], selected: null, priority: 'NORMAL', ticket: null, checkInCode: '',
      priorities: [{ label: _tr('Загальна черга'), value: 'NORMAL' }, { label: _tr('Пільгова категорія'), value: 'BENEFIT' }, { label: _tr('З дитиною'), value: 'CHILD' }]
    };
  },
  created () { this.load(); },
  beforeDestroy () { clearTimeout(this.resetTimer); },
  methods: {
    async load () {
      const res = await this.callApi(() => this.$api.queuePublicServices(this.tenantId));
      if (res) this.services = res;
    },
    show (t) {
      this.ticket = t;
      clearTimeout(this.resetTimer);
      this.resetTimer = setTimeout(this.reset, 60000);
    },
    async take () {
      const t = await this.callApi(() => this.$api.queuePublicTake(this.tenantId, { service: this.selected, priority: this.priority }));
      if (t) this.show(t);
    },
    async checkIn () {
      const t = await this.callApi(() => this.$api.queuePublicCheckIn(this.tenantId, this.checkInCode));
      if (t) { this.checkInCode = ''; this.show(t); }
    },
    print () { window.print(); },
    reset () { this.ticket = null; this.selected = null; this.priority = 'NORMAL'; }
  }
};
</script>

<style scoped>
.kiosk-btn { min-height: 96px; border: 2px solid var(--q-color-primary); }
.kiosk-ticket { max-width: 420px; background: #fff; border-radius: 12px; box-shadow: 0 2px 16px rgba(0,0,0,.08); }
.kiosk-number { font-size: 88px; line-height: 1.1; letter-spacing: 2px; }
@media print { .no-print { display: none; } .kiosk-ticket { box-shadow: none; } }
</style>
