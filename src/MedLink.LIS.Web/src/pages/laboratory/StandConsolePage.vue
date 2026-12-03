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
import { formatNumber, formatTime } from '../../utils/format';

export default {
  name: 'StandConsolePage',
  mixins: [apiMixin],
  data () {
    return {
      status: null,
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
  created () { this.load(); },
  methods: {
    num (v) { return formatNumber(v); },
    async load () {
      const s = await this.callApi(() => this.$api.standConsoleStatus(), { silent: true });
      if (s) this.status = s;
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
