<template>
  <!-- Пульт показу: стан організації, повернення до вихідного стану, сценарні події (виконуються сервісами ЛІС) -->
  <div data-testid="standConsolePage">
    <page-header :title="$tr('Пульт показу')" icon="fas fa-gamepad" :breadcrumbs="[{ label: $tr('Пульт показу') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>

    <div v-if="status && status.enabled === false" class="text-grey-7">{{ $tr('Пульт вимкнено') }}</div>
    <template v-else-if="status">
      <div class="row q-col-gutter-md">
        <div class="col-12 col-md-6">
          <q-card flat bordered>
            <q-card-section class="text-subtitle1">{{ $tr('Події') }}</q-card-section>
            <q-list separator>
              <q-item v-for="e in events" :key="e.kind">
                <q-item-section avatar><q-icon :name="e.icon" :color="e.color" /></q-item-section>
                <q-item-section>
                  <q-item-label>{{ e.label }}</q-item-label>
                  <q-item-label caption>{{ e.hint }}</q-item-label>
                </q-item-section>
                <q-item-section side class="row items-center no-wrap">
                  <q-input v-if="e.kind === 'mass-casualty'" v-model.number="massCount" type="number" dense outlined :min="1" :max="50" style="width: 80px" class="q-mr-sm" />
                  <q-btn unelevated :color="e.color" :label="$tr('Запустити')" :loading="busy === e.kind" :disable="!!busy" @click="fire(e)" />
                </q-item-section>
              </q-item>
            </q-list>
          </q-card>
        </div>
        <div class="col-12 col-md-6">
          <q-card flat bordered>
            <q-card-section class="text-subtitle1">{{ $tr('Дані організації') }}</q-card-section>
            <q-markup-table dense flat>
              <tbody>
                <tr v-for="c in countRows" :key="c.key"><td>{{ c.label }}</td><td class="text-right text-weight-medium">{{ num(status.counts && status.counts[c.key]) }}</td></tr>
              </tbody>
            </q-markup-table>
            <q-card-actions align="right" v-if="status.demoOrganization">
              <q-btn unelevated color="negative" icon="restart_alt" :label="$tr('Повернути до вихідного стану')" :loading="busy === 'reset'" :disable="!!busy" @click="reset" />
            </q-card-actions>
          </q-card>
        </div>
      </div>

      <q-card flat bordered class="q-mt-md" v-if="fresh && fresh.tenant" data-testid="standFreshness">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-subtitle1 col">{{ $tr('Свіжість даних') }}</div>
          <q-btn flat color="primary" icon="ac_unit" v-if="!frozen" :label="$tr('Заморозити на добу')" :disable="!!busy" :loading="busy === 'freeze'" @click="freeze" />
          <q-btn flat color="primary" icon="play_arrow" v-else :label="$tr('Зняти заморозку')" :disable="!!busy" :loading="busy === 'freeze'" @click="unfreeze" />
          <q-btn unelevated color="primary" icon="update" class="q-ml-sm" :label="$tr('Актуалізувати зараз')" :disable="!!busy || frozen" :loading="busy === 'roll'" @click="roll" />
        </q-card-section>
        <q-card-section class="q-pt-sm">
          <q-banner v-if="frozen" dense rounded class="bg-blue-1 q-mb-sm">{{ $tr('Дані заморожено до {0}', [dateTime(fresh.freeze.until)]) }}<span v-if="fresh.freeze.reason"> · {{ fresh.freeze.reason }}</span></q-banner>
          <div class="text-grey-7" v-if="fresh.lastRun">{{ $tr('Остання актуалізація: {0}, додано замовлень: {1}', [dateTime(fresh.lastRun.finishedAt || fresh.lastRun.startedAt), num(fresh.lastRun.ordersAdded)]) }}</div>
        </q-card-section>
        <q-markup-table dense flat>
          <tbody>
            <tr v-for="i in fresh.tenant.invariants" :key="i.code">
              <td style="width: 32px"><q-icon :name="i.ok ? 'check_circle' : 'error'" :color="i.ok ? 'positive' : (i.repairable ? 'negative' : 'warning')" /></td>
              <td>{{ i.title }}</td>
              <td class="text-grey-8">{{ i.actual }}</td>
            </tr>
          </tbody>
        </q-markup-table>
      </q-card>

      <q-card flat bordered class="q-mt-md" v-if="log.length">
        <q-card-section class="text-subtitle1">{{ $tr('Журнал подій') }}</q-card-section>
        <q-list dense separator>
          <q-item v-for="(l, i) in log" :key="i">
            <q-item-section side class="mono text-grey-7">{{ l.at }}</q-item-section>
            <q-item-section>
              <q-item-label>{{ l.title }}</q-item-label>
              <q-item-label caption>{{ l.text }}</q-item-label>
            </q-item-section>
            <q-item-section side v-if="l.orderId">
              <router-link :to="{ name: 'lab-order-card', params: { id: l.orderId } }" class="text-primary">{{ $tr('Відкрити') }}</router-link>
            </q-item-section>
          </q-item>
        </q-list>
      </q-card>
    </template>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { formatNumber, formatTime, formatDateTime } from '../../utils/format';

export default {
  name: 'StandConsolePage',
  mixins: [apiMixin],
  data () {
    return {
      status: null,
      fresh: null,
      busy: '',
      massCount: 5,
      log: [],
      events: [
        { kind: 'mis-referral', label: _tr('Надійшло направлення з МІС'), hint: _tr('Термінове направлення з приймального відділення'), icon: 'fas fa-hospital-user', color: 'primary' },
        { kind: 'analyzer-result', label: _tr('Прийшов результат з аналізатора'), hint: _tr('Гази крові й електроліти з ургентного аналізатора'), icon: 'fas fa-microscope', color: 'primary' },
        { kind: 'critical', label: _tr('Критичне значення'), hint: _tr('Результат з аналізатора з критичними показниками'), icon: 'fas fa-exclamation-triangle', color: 'deep-orange' },
        { kind: 'mass-casualty', label: _tr('Масове надходження'), hint: _tr('Тимчасові картки і панель «Травма»'), icon: 'fas fa-ambulance', color: 'negative' }
      ],
      countRows: [
        { key: 'departments', label: _tr('Підрозділи') },
        { key: 'employees', label: _tr('Співробітники') },
        { key: 'analyzers', label: _tr('Аналізатори') },
        { key: 'districts', label: _tr('Клініки-замовники') },
        { key: 'reagentLots', label: _tr('Партії реагентів') },
        { key: 'patients', label: _tr('Пацієнти') },
        { key: 'orders', label: _tr('Замовлення') },
        { key: 'citoOrders', label: _tr('З них CITO') },
        { key: 'results', label: _tr('Результати') },
        { key: 'panicCalls', label: _tr('Повідомлення про критичні') },
        { key: 'isolates', label: _tr('Ізоляти') }
      ]
    };
  },
  computed: {
    frozen () { return !!(this.fresh && this.fresh.freeze && this.fresh.freeze.active); }
  },
  created () { this.load(); },
  methods: {
    num (v) { return formatNumber(v); },
    dateTime (v) { return formatDateTime(v); },
    async load () {
      const s = await this.callApi(() => this.$api.standConsoleStatus(), { silent: true });
      if (s) this.status = s;
      if (s && s.enabled !== false && s.standProfile) {
        const f = await this.callApi(() => this.$api.standConsoleFreshness(), { silent: true });
        if (f) this.fresh = f;
      }
    },
    async roll () {
      this.busy = 'roll';
      try {
        const r = await this.callApi(() => this.$api.standConsoleRollForward());
        const t = r && r.tenants && r.tenants[0];
        if (t) {
          this.push(_tr('Актуалізація даних'), _tr('Додано замовлень: {0}, відновлено: {1}', [formatNumber(t.ordersAdded), formatNumber(t.repaired)]));
          this.load();
        }
      } finally { this.busy = ''; }
    },
    async freeze () {
      this.busy = 'freeze';
      try {
        if (await this.callApi(() => this.$api.standConsoleFreeze({ hours: 24 }))) this.load();
      } finally { this.busy = ''; }
    },
    async unfreeze () {
      this.busy = 'freeze';
      try {
        if (await this.callApi(() => this.$api.standConsoleUnfreeze())) this.load();
      } finally { this.busy = ''; }
    },
    push (title, text, orderId) {
      this.log.unshift({ at: formatTime(new Date()), title, text, orderId });
      this.log.splice(30);
    },
    describe (kind, r) {
      if (kind === 'mass-casualty') return { text: _tr('Тимчасових карток: {0}', [r.count]), orderId: null };
      if (kind === 'mis-referral') return { text: [r.referralNumber, r.patient].filter(Boolean).join(' · '), orderId: r.orderId };
      return { text: _tr('{0} · {1} · прийнято показників: {2}, критичних: {3}', [r.orderNumber, r.patient, r.accepted, r.critical]), orderId: r.orderId };
    },
    async fire (e) {
      this.busy = e.kind;
      try {
        const r = await this.callApi(() => this.$api.standConsoleEvent(e.kind, e.kind === 'mass-casualty' ? { count: this.massCount } : {}));
        if (r) {
          const d = this.describe(e.kind, r);
          this.push(e.label, d.text, d.orderId);
          this.load();
        }
      } finally { this.busy = ''; }
    },
    reset () {
      this.$q.dialog({ title: _tr('Повернути до вихідного стану'), message: _tr('Замовлення, пацієнти й результати організації буде створено заново.'), cancel: true, persistent: true })
        .onOk(async () => {
          this.busy = 'reset';
          try {
            const r = await this.callApi(() => this.$api.standConsoleReset());
            if (r) {
              this.push(_tr('Повернення до вихідного стану'), _tr('Замовлень: {0}', [formatNumber(r.counts && r.counts.orders)]));
              this.load();
            }
          } finally { this.busy = ''; }
        });
    }
  }
};
</script>
