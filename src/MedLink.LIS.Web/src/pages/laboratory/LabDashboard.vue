            <q-item v-for="a in gatewayAnalyzers" :key="'a' + a.id" :clickable="canReadReports" :to="canReadReports ? analyzerQueueLink(a.id) : undefined" :data-testid="`dashAnalyzer-${a.code || a.id}`">
              <q-item-section avatar><q-icon name="memory" :color="a.isOnline ? 'positive' : 'grey-5'" /></q-item-section>
              <q-item-section>
                <q-item-label>{{ a.name }}<q-tooltip>{{ a.code }}</q-tooltip></q-item-label>
                <q-item-label caption>{{ $tr('Останнє повідомлення: {0}', [_f('datetime')(a.lastMessageAt)]) }} <span v-if="a.lastError" class="text-negative">· {{ a.lastError }}</span></q-item-label>
                <q-item-label v-if="analyzerWork[a.id]" caption class="row q-gutter-xs q-mt-xs">
                  <q-badge color="grey-7" :label="$tr('У черзі: {0}', [analyzerWork[a.id].queue])" />
                  <q-badge v-if="analyzerWork[a.id].inAnalysis" color="primary" :label="$tr('В аналізі: {0}', [analyzerWork[a.id].inAnalysis])" />
                  <q-badge v-if="analyzerWork[a.id].results" color="teal-6" :label="$tr('Очікує верифікації: {0}', [analyzerWork[a.id].results])" data-testid="dashAwaitingVerification" />
                </q-item-label>
              </q-item-section>
              <q-item-section side>
                <q-badge :color="a.isOnline ? 'positive' : 'grey-6'" :label="a.isOnline ? $tr('онлайн') : $tr('офлайн')" />
              </q-item-section>
            </q-item>
<template>
  <div data-testid="dashboardPage" class="lab-dashboard">
    <page-header :title="$tr('Дашборд лабораторії')" icon="fas fa-tachometer-alt" :subtitle="subtitle">
      <q-btn data-guide-id="dashboard-refresh" flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <q-btn data-testid="dashCreateOrder" unelevated color="primary" icon="add" :label="$tr('Нове направлення')" :to="{ name: 'lab-orders', query: { create: 1 } }" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <!-- Майстер першого запуску: видно лише адміністратору, поки немає першого замовлення -->
    <first-run-wizard />

    <!-- Лічильники -->
    <div class="row q-col-gutter-md q-mb-md">
      <div v-for="tile in tiles" :key="tile.key" class="col-6 col-sm-4 col-md-2">
        <router-link :to="tile.to" style="text-decoration: none">
          <div data-guide-id="dashboard-tiles" class="kpi-tile" :class="tile.cls" :data-testid="`dashTile-${tile.key}`">
            <div class="kpi-tile__label">{{ tile.label }}</div>
            <div class="kpi-tile__value">{{ loaded ? tile.value : '—' }}</div>
            <div class="kpi-tile__hint">{{ loaded ? tile.hint : '' }}</div>
          </div>
        </router-link>
      </div>
    </div>

    <div class="row q-col-gutter-md">
      <!-- Черга CITO -->
      <div class="col-12 col-lg-6">
        <div class="medlink-card">
          <div class="medlink-card__title">
            <span data-guide-id="dashboard-cito-title"><q-icon name="bolt" color="deep-orange-6" class="q-mr-xs" />{{ $tr('Черга CITO') }}</span>
            <q-btn data-guide-id="dashboard-cito-all" flat dense size="sm" color="primary" :label="$tr('Усі замовлення')" :to="{ name: 'lab-orders', query: { cito: 'true' } }" />
          </div>
          <q-table
            :data="citoOrders"
            :columns="citoColumns"
            row-key="id"
            dense
            flat
            hide-pagination
            :pagination="{ rowsPerPage: 8 }"
            :loading="loading"
            :no-data-label="$tr('Термінових замовлень у черзі немає')"
            @row-click="(e, row) => $router.push({ name: 'lab-order-card', params: { id: row.id } })"
            class="cursor-pointer"
          >
            <template v-slot:body-cell-status="props">
              <q-td :props="props"><status-chip :value="props.row.status" type="order" /></q-td>
            </template>
            <template v-slot:body-cell-orderDatetime="props">
              <q-td :props="props">{{ props.row.orderDatetime | datetime }}</q-td>
            </template>
          </q-table>
        </div>
      </div>

      <!-- Критичні значення без сповіщення -->
      <div v-if="canReadResults" class="col-12 col-lg-6">
        <div class="medlink-card">
          <div class="medlink-card__title">
            <span data-guide-id="dashboard-panic-title"><q-icon name="priority_high" color="negative" class="q-mr-xs" />{{ $tr('Критичні значення без сповіщення') }}</span>
            <q-btn data-guide-id="dashboard-panic-log" flat dense size="sm" color="negative" :label="$tr('Журнал дзвінків')" :to="{ name: 'lab-validation', query: { tab: 'panic' } }" />
          </div>
          <q-table
            :data="panicPending"
            :columns="panicColumns"
            row-key="resultId"
            dense
            flat
            hide-pagination
            :pagination="{ rowsPerPage: 8 }"
            :loading="loading"
            :no-data-label="$tr('Усі критичні результати опрацьовано')"
          >
            <template v-slot:body-cell-value="props">
              <q-td :props="props"><span class="val-critical">{{ props.row.value | num }} {{ props.row.unit }}</span></q-td>
            </template>
            <template v-slot:body-cell-flag="props">
              <q-td :props="props"><flag-marker :flag="props.row.flag" show-label /></q-td>
            </template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props">
                <q-btn size="sm" dense color="negative" icon="call" :label="$tr('Дзвінок')" :to="{ name: 'lab-validation', query: { tab: 'panic', resultId: props.row.resultId } }" />
              </q-td>
            </template>
          </q-table>
        </div>
      </div>

      <!-- Lockout ВКЯ -->
      <div class="col-12 col-md-6 col-lg-4">
        <div class="medlink-card">
          <div class="medlink-card__title">
            <span data-guide-id="dashboard-lockout"><q-icon name="lock" color="purple-6" class="q-mr-xs" />{{ $tr('Блокування ВКЯ') }}</span>
            <q-btn flat dense size="sm" color="primary" :label="$tr('ВКЯ')" :to="{ name: 'lab-qc', query: { tab: 'lockouts' } }" />
          </div>
          <q-list v-if="lockouts.length" dense separator>
            <q-item v-for="l in lockouts" :key="l.id">
              <q-item-section avatar><q-icon name="lock" color="negative" /></q-item-section>
              <q-item-section>
                <q-item-label>{{ analyzerName(l.analyzerId) }} <span v-if="l.testCode" class="text-grey-7">· {{ testTitle(l.testCode) }}</span></q-item-label>
                <q-item-label caption>{{ $tr('{0} · з {1}', [l.reason, _f('datetime')(l.startedAt)]) }}</q-item-label>
              </q-item-section>
            </q-item>
          </q-list>
          <loading-block v-else-if="!loaded" />
          <empty-state v-else :title="$tr('Активних блокувань немає')" icon="lock_open" :hint="$tr('Усі аналізатори в контролі')" />
        </div>
      </div>

      <!-- Коннектори / аналізатори -->
      <div class="col-12 col-md-6 col-lg-4">
        <div data-testid="dashDevicesCard" class="medlink-card">
          <div class="medlink-card__title">
            <span><q-icon name="wifi" color="teal-6" class="q-mr-xs" />{{ $tr('Шлюз аналізаторів') }}</span>
            <q-btn data-guide-id="dashboard-conn" flat dense size="sm" color="primary" :label="$tr('Коннектори')" :to="{ name: 'lab-analyzers' }" />
          </div>
          <q-list v-if="connectors.length || gatewayAnalyzers.length" dense separator>
            <q-item v-for="c in connectors" :key="'c' + c.id">
              <q-item-section avatar><q-icon :name="c.status === 'ACTIVE' ? 'wifi' : 'wifi_off'" :color="c.status === 'ACTIVE' ? 'positive' : 'negative'" /></q-item-section>
              <q-item-section>
                <q-item-label>{{ c.name }}</q-item-label>
                <q-item-label caption>{{ $tr('Остання активність: {0} · у буфері: {1}', [_f('datetime')(c.lastHeartbeatAt), c.bufferedCount || 0]) }}</q-item-label>
              </q-item-section>
              <q-item-section side><status-chip :value="c.status" type="connector" dense /></q-item-section>
            </q-item>
            <q-item v-for="a in gatewayAnalyzers" :key="'a' + a.id">
              <q-item-section avatar><q-icon name="memory" :color="a.isOnline ? 'positive' : 'grey-5'" /></q-item-section>
              <q-item-section>
                <q-item-label>{{ a.name }}<q-tooltip>{{ a.code }}</q-tooltip></q-item-label>
                <q-item-label caption>{{ $tr('Останнє повідомлення: {0}', [_f('datetime')(a.lastMessageAt)]) }} <span v-if="a.lastError" class="text-negative">· {{ a.lastError }}</span></q-item-label>
              </q-item-section>
              <q-item-section side>
                <q-badge :color="a.isOnline ? 'positive' : 'grey-6'" :label="a.isOnline ? $tr('онлайн') : $tr('офлайн')" />
              </q-item-section>
            </q-item>
          </q-list>
          <loading-block v-else-if="!loaded" />
          <empty-state v-else :title="$tr('Коннектори не налаштовані')" icon="router" :hint="$tr('Створіть інсталяцію коннектора та додайте аналізатори')" />
        </div>
      </div>

      <!-- TAT за останні 24 год (право «Звіти»): ковзне вікно, а не календарна доба — одразу після півночі віджет не порожній -->
      <div v-if="canReadReports" class="col-12 col-lg-4">
        <div data-testid="dashTatCard" class="medlink-card">
          <div class="medlink-card__title">
            <span><q-icon name="timer" color="indigo-5" class="q-mr-xs" />{{ $tr('TAT за 24 год') }}</span>
            <q-btn data-guide-id="dashboard-tat-btn" flat dense size="sm" color="primary" :label="$tr('Аналітика')" :to="{ name: 'lab-analytics-tat' }" />
          </div>
          <div v-if="tat && tat.completed" class="q-pa-md">
            <div class="row q-col-gutter-sm q-mb-sm">
              <div class="col-6">
                <div data-testid="dashTatMedian" data-guide-id="dashboard-tiles" class="kpi-tile kpi-tile--accent">
                  <div class="kpi-tile__label">{{ $tr('Медіана') }}</div>
                  <div class="kpi-tile__value">{{ tat.medianMin | minutes }}</div>
                </div>
              </div>
              <div class="col-6">
                <div data-guide-id="dashboard-tiles" class="kpi-tile" :class="tat.slaViolations ? 'kpi-tile--negative' : 'kpi-tile--positive'">
                  <div class="kpi-tile__label">P90</div>
                  <div class="kpi-tile__value">{{ tat.p90Min | minutes }}</div>
                  <div class="kpi-tile__hint">{{ $tr('порушень SLA: {0}', [tat.slaViolations || 0]) }}</div>
                </div>
              </div>
            </div>
            <div v-for="s in (tat.stages || [])" :key="s.name" class="row items-center q-mb-xs" style="font-size: 12.5px">
              <div class="col-4 text-grey-8">{{ stageLabel(s.name) }}</div>
              <div class="col-8">
                <div class="tat-bar bg-primary" :style="{ width: stageWidth(s) }">{{ s.medianMin | minutes }}</div>
              </div>
            </div>
          </div>
          <loading-block v-else-if="!loaded" />
          <empty-state v-else :title="$tr('Даних TAT ще немає')" icon="timer_off" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { mapState } from 'vuex';
import apiMixin from '../../mixins/apiMixin';
import testNamesMixin from '../../mixins/testNamesMixin';
import { getOperationAccessLevel } from '../../services/securityService';
import FirstRunWizard from '../../components/admin/FirstRunWizard.vue';

function plural (n, forms) {
  const a = Math.abs(n) % 100; const b = a % 10;
  if (a > 10 && a < 20) return forms[2];
  if (b > 1 && b < 5) return forms[1];
  return b === 1 ? forms[0] : forms[2];
}

/** Вікно віджета TAT, год: від «зараз − 24 год» до «зараз» (дата й час в UTC). */
const TAT_WINDOW_HOURS = 24;
const tatWindow = (now = Date.now()) => ({ from: new Date(now - TAT_WINDOW_HOURS * 3600000).toISOString(), to: new Date(now).toISOString() });

const STAGE_LABELS = {
  order: _tr('Замовлення'),
  collected: _tr('Забір'),
  received: _tr('Прийом'),
  resulted: _tr('Результат'),
  verified: _tr('Верифікація'),
  released: _tr('Видача'),
  'order→collected': _tr('Замовлення → забір'),
  'collected→received': _tr('Забір → прийом'),
  'received→resulted': _tr('Прийом → результат'),
  'resulted→verified': _tr('Результат → верифікація'),
  'verified→released': _tr('Верифікація → видача')
};

export default {
  name: 'LabDashboard',
  mixins: [apiMixin, testNamesMixin],
  components: { FirstRunWizard },
  data () {
    return {
      citoOrders: [],
      analyzerWork: {},
      panicPending: [],
      tat: null,
      loaded: false,
      citoColumns: [
        { name: 'orderNumber', label: '№', field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => (r.patient && (r.patient.fullName || `${r.patient.lastName || ''} ${r.patient.firstName || ''}`)) || r.patientName || '—', align: 'left' },
        { name: 'orderDatetime', label: _tr('Створено'), field: 'orderDatetime', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'center' }
      ],
      panicColumns: [
        { name: 'patientName', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'testCode', label: _tr('Тест'), field: r => r.testName || r.testCode, align: 'left' },
        { name: 'value', label: _tr('Значення'), field: 'value', align: 'right' },
        { name: 'flag', label: _tr('Прапорець'), field: 'flag', align: 'center' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    ...mapState('laboratory', ['summary', 'connectors', 'analyzers', 'activeLockouts']),
    // у блоці коннекторів — лише прилади, підключені до шлюзу (без «офлайн» для приладів із неналаштованим підключенням:
    // без коннектора або без параметрів з'єднання — те саме правило, що й у бейджі шлюзу)
    gatewayAnalyzers () { return this.analyzers.filter(a => a.connectorId && a.connectionConfigured !== false); },
    lockouts () { return this.activeLockouts; },
    canReadResults () { return getOperationAccessLevel(this.$store.state.context.rights, 'ResultsRead') > 0; },
    /** analytics/tat вимагає ReportsRead — без права віджет TAT не показується і запит не виконується */
    canReadReports () { return getOperationAccessLevel(this.$store.state.context.rights, 'ReportsRead') > 0; },
    subtitle () {
      const me = this.$store.getters['context/currentEmployee'];
      return me ? _tr('Працюю як: {0}', [me.fullName || me.name]) : _tr('Операційний стан лабораторії за сьогодні');
    },
    tiles () {
      const s = this.summary || {};
      const tiles = [
        { key: 'pending', label: _tr('Очікують'), value: s.pending || 0, hint: _tr('тестів у роботі'), cls: 'kpi-tile--accent', to: { name: 'lab-workstation' } },
        { key: 'review', label: _tr('Очікує лікаря'), value: s.needsReview || 0, hint: _tr('на верифікацію'), cls: 'kpi-tile--warning', to: { name: 'lab-validation' } },
        { key: 'panic', label: _tr('Критичні значення'), value: s.panic || 0, hint: _tr('без сповіщення'), cls: 'kpi-tile--negative', to: { name: 'lab-validation', query: { tab: 'panic' } } },
        { key: 'cito', label: 'CITO', value: s.cito || 0, hint: _tr('термінових замовлень'), cls: 'kpi-tile--negative', to: { name: 'lab-orders', query: { cito: 'true' } } },
        { key: 'auto', label: _tr('Автоверифіковано'), value: s.autoVerifiedToday || 0, hint: _tr('сьогодні'), cls: 'kpi-tile--positive', to: { name: 'lab-workstation', query: { status: 'AUTO_VERIFIED' } } },
        { key: 'lock', label: _tr('Блокування ВКЯ'), value: this.lockouts.length, hint: _tr('активних блокувань'), cls: 'kpi-tile--warning', to: { name: 'lab-qc', query: { tab: 'lockouts' } } },
        { key: 'dist', label: _tr('Направлення МІС до розподілу'), value: s.distributionPending || 0, hint: _tr('направлень чекають розподілу'), cls: 'kpi-tile--warning', to: { name: 'lab-incoming-referrals' } },
        { key: 'noeq', label: _tr('Показники без приладу'), value: s.noEquipment || 0, hint: plural(s.noEquipment || 0, [_tr('показник не закріплено'), _tr('показники не закріплено'), _tr('показників не закріплено')]), cls: 'kpi-tile--negative', to: { name: 'lab-work' } }
      ];
      return this.canReadResults ? tiles : tiles.filter(t => !['pending', 'review', 'panic', 'auto'].includes(t.key));
    }
  },
  created () {
    this.load();
  },
  methods: {
    async load () {
      this.loading = true;
      this.apiError = null;
      await this.$store.dispatch('laboratory/refreshStatus');
      const results = await Promise.allSettled([
        this.$api.getOrders({ cito: true, pageSize: 8, status: 'NEW,COLLECTED,IN_TRANSIT,RECEIVED,IN_PROGRESS' }),
        this.canReadResults ? this.$api.panicPending() : Promise.resolve([]),
        this.canReadReports ? this.$api.tat(tatWindow()) : Promise.resolve(null),
        this.canReadReports ? this.$api.workSummary({ status: 'active' }) : Promise.resolve(null)
      ]);
      if (results[0].status === 'fulfilled') this.citoOrders = this.asList(results[0].value);
      if (results[1].status === 'fulfilled') this.panicPending = this.asList(results[1].value);
      if (results[2].status === 'fulfilled') this.tat = results[2].value;
      if (results[3].status === 'fulfilled' && results[3].value) this.analyzerWork = Object.fromEntries(((results[3].value.analyzers) || []).map(a => [a.id, a]));
      const failed = results.find(r => r.status === 'rejected');
      if (failed && !this.apiOffline) this.apiError = failed.reason.userMessage || _tr('Частину даних не вдалося завантажити');
      this.loading = false;
      this.loaded = true;
    },
    /** Черга конкретного аналізатора: «Робота за направленнями», вкладка «Аналізатори», вибрана плитка приладу */
    analyzerQueueLink (id) { return { name: 'lab-work', query: { tab: 'analyzers', analyzer: id } }; },
    analyzerName (id) {
      const a = this.analyzers.find(x => x.id === id);
      return a ? a.name : (id || _tr('Аналізатор'));
    },
    stageLabel (name) { return STAGE_LABELS[name] || name; },
    stageWidth (s) {
      const max = Math.max(...(this.tat.stages || []).map(x => Number(x.medianMin) || 0), 1);
      return `${Math.max(8, Math.round((Number(s.medianMin) || 0) / max * 100))}%`;
    }
  }
};
</script>
