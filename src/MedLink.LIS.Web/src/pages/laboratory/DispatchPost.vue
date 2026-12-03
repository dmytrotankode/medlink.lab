<template>
  <div class="dispatch-page" data-testid="dispatchPage">
    <page-header :title="$tr('Диспетчерський пост')" icon="fas fa-broadcast-tower" :breadcrumbs="[{ label: $tr('Диспетчерський пост') }]">
      <span class="text-caption text-grey-7 q-mr-sm" data-guide-id="dispatch-updated" data-testid="dispatchUpdated">
        {{ $tr('Оновлено {0}', [updatedLabel]) }}
      </span>
      <q-toggle v-model="auto" dense color="primary" :label="$tr('Автооновлення')" data-guide-id="dispatch-auto" @input="restartTimer" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="dispatch-refresh" @click="load" />
      <q-btn v-if="canConfigure" flat dense color="primary" icon="tune" :label="$tr('Налаштувати панелі')" data-guide-id="dispatch-settings" data-testid="dispatchSettings" @click="openSettings" />
    </page-header>

    <!-- Зведення -->
    <div class="row q-gutter-sm q-mb-sm" data-guide-id="dispatch-summary">
      <q-chip square color="blue-grey-1" text-color="blue-grey-9" icon="assignment">{{ $tr('В роботі:') }} <b class="q-ml-xs">{{ summary.openOrders || 0 }}</b></q-chip>
      <q-chip square :color="summary.overdue ? 'red-1' : 'grey-2'" :text-color="summary.overdue ? 'red-9' : 'grey-8'" icon="alarm">{{ $tr('Прострочені:') }} <b class="q-ml-xs">{{ summary.overdue || 0 }}</b></q-chip>
      <q-chip square :color="summary.cito ? 'orange-1' : 'grey-2'" :text-color="summary.cito ? 'orange-10' : 'grey-8'" icon="bolt">CITO: <b class="q-ml-xs">{{ summary.cito || 0 }}</b></q-chip>
    </div>

    <div v-if="!panels.length && !loading" class="text-grey-7 q-pa-md" data-testid="dispatchEmpty">{{ $tr('Усі панелі вимкнено') }}</div>

    <div class="row q-col-gutter-sm">
      <div v-for="p in panels" :key="p.code" :class="panelCols(p)" :data-guide-id="'dispatch-panel-' + p.code.toLowerCase()" :data-testid="'dispatchPanel-' + p.code">
        <q-card flat bordered :class="'dispatch-card sev-' + p.severity">
          <q-card-section class="q-pb-xs row items-center no-wrap">
            <q-icon :name="sevIcon(p.severity)" :color="sevColor(p.severity)" size="sm" class="q-mr-sm" />
            <div class="text-subtitle2 col">{{ p.title }}</div>
            <q-badge v-if="p.count != null" :color="p.count ? sevColor(p.severity) : 'grey-5'" :label="p.count" />
          </q-card-section>
          <q-card-section class="q-pt-xs dispatch-body">
            <!-- Етапи -->
            <template v-if="p.code === 'STAGES'">
              <div class="row q-col-gutter-xs">
                <div v-for="s in p.stages" :key="s.stage" class="col-4 col-sm-2">
                  <div :class="'stage-tile sev-' + s.severity" :data-testid="'stage-' + s.stage">
                    <div class="text-h6">{{ s.orders }}</div>
                    <div class="text-caption">{{ s.label }}</div>
                    <div v-if="s.cito" class="text-caption text-orange-9">CITO: {{ s.cito }}</div>
                    <div v-if="s.stuck" class="text-caption text-red-9">{{ $tr('затримано: {0}', [s.stuck]) }}</div>
                  </div>
                </div>
              </div>
              <div class="q-mt-sm text-caption text-grey-8">
                {{ $tr('Проби:') }} <span v-for="s in p.samples" :key="s.status" class="q-mr-sm">{{ sampleLabel(s.status) }} <b>{{ s.count }}</b></span>
                <span v-if="!p.samples.length">{{ $tr('немає') }}</span>
              </div>
            </template>

            <!-- Прострочені / CITO -->
            <q-list v-else-if="p.code === 'OVERDUE' || p.code === 'CITO'" dense separator>
              <q-item v-for="o in p.items" :key="o.orderId" clickable :to="{ name: 'lab-order-card', params: { id: o.orderId } }" :data-testid="'dispatchOrder-' + o.orderNumber">
                <q-item-section avatar><q-icon :name="sevIcon(o.severity)" :color="sevColor(o.severity)" /></q-item-section>
                <q-item-section>
                  <q-item-label><b>{{ o.orderNumber }}</b><q-badge v-if="o.isCito || p.code === 'CITO'" color="orange" label="CITO" class="q-ml-xs" /> {{ o.patientName }}</q-item-label>
                  <q-item-label caption>{{ o.statusLabel }}<span v-if="o.department"> · {{ o.department }}</span></q-item-label>
                </q-item-section>
                <q-item-section side>
                  <span v-if="o.overdueMinutes != null" :class="'text-' + sevColor(o.severity)">+{{ duration(o.overdueMinutes) }}</span>
                  <span v-else :class="'text-' + sevColor(o.severity)">{{ duration(o.ageMinutes) }}</span>
                </q-item-section>
              </q-item>
              <q-item v-if="!p.items.length"><q-item-section class="text-grey-6">{{ $tr('Немає') }}</q-item-section></q-item>
            </q-list>

            <!-- Прилади й коннектори -->
            <template v-else-if="p.code === 'ANALYZERS'">
              <div class="text-caption text-grey-8 q-mb-xs">
                {{ $tr('Прилади онлайн:') }} <b>{{ p.analyzersOnline }}</b> {{ $tr('з {0} · коннектори онлайн:', [p.analyzersTotal]) }} <b>{{ p.connectorsOnline }}</b> {{ $tr('з {0}', [p.connectorsTotal]) }}
              </div>
              <q-list dense separator>
                <q-item v-for="c in p.connectors" :key="c.id" :data-testid="'dispatchConnector-' + c.name">
                  <q-item-section avatar><q-icon name="lan" :color="sevColor(c.severity)" /></q-item-section>
                  <q-item-section><q-item-label>{{ c.name }} </q-item-label>
                    <q-item-label caption>{{ $tr('{0} · буфер: {1}', [c.isOnline ? $tr('онлайн') : $tr('немає зв’язку'), c.bufferedCount]) }}</q-item-label></q-item-section>
                </q-item>
                <q-item v-for="a in p.analyzers" :key="a.id" :data-testid="'dispatchAnalyzer-' + a.code">
                  <q-item-section avatar><q-icon name="biotech" :color="sevColor(a.severity)" /></q-item-section>
                  <q-item-section>
                    <q-item-label>{{ a.name }}</q-item-label>
                    <q-item-label caption>
                      {{ a.kind === 'MANUAL' ? $tr('ручний') : (a.isOnline ? $tr('онлайн') : ($tr('офлайн') + ' ') + duration(a.offlineMinutes)) }}<span v-if="a.serviceStatus !== 'ACTIVE'"> {{ $tr('· обслуговування') }}</span>
                      <span v-if="a.lockouts"> {{ $tr('· блокування ВКЯ: {0}', [a.lockouts]) }}</span><span v-if="a.queue"> {{ $tr('· у черзі: {0}', [a.queue]) }}</span>
                    </q-item-label>
                  </q-item-section>
                </q-item>
              </q-list>
            </template>

            <!-- Черги підрозділів -->
            <q-list v-else-if="p.code === 'SECTIONS'" dense separator>
              <q-item v-for="s in p.items" :key="s.sectionId" :data-testid="'dispatchSection-' + s.code">
                <q-item-section avatar><q-icon name="science" :color="sevColor(s.severity)" /></q-item-section>
                <q-item-section>
                  <q-item-label>{{ s.name }}</q-item-label>
                  <q-item-label caption>{{ $tr('напрямлень: {0} · CITO: {1} · прострочених: {2}', [s.orders, s.cito, s.overdueOrders]) }}</q-item-label>
                </q-item-section>
                <q-item-section side><div class="text-right"><b>{{ s.tests }}</b> {{ $tr('показників') }}<div class="text-caption">{{ $tr('чекає {0}', [duration(s.oldestWaitMinutes)]) }}</div></div></q-item-section>
              </q-item>
              <q-item v-if="!p.items.length"><q-item-section class="text-grey-6">{{ $tr('Черг немає') }}</q-item-section></q-item>
            </q-list>

            <!-- Критичні значення -->
            <q-list v-else-if="p.code === 'CRITICALS'" dense separator>
              <q-item v-for="a in p.items" :key="a.alertId" clickable :to="{ name: 'lab-validation' }" :data-testid="'dispatchCritical-' + a.orderNumber">
                <q-item-section avatar><q-icon :name="sevIcon(a.severity)" :color="sevColor(a.severity)" /></q-item-section>
                <q-item-section>
                  <q-item-label><b>{{ a.orderNumber }}</b> · {{ a.testName || a.testCode }} <q-badge color="red" :label="flagLabel(a.flag)" /></q-item-label>
                  <q-item-label caption>{{ a.statusLabel }}<span v-if="a.doctorName"> · {{ a.doctorName }}</span></q-item-label>
                </q-item-section>
                <q-item-section side><span :class="'text-' + sevColor(a.severity)">{{ duration(a.ageMinutes) }}</span></q-item-section>
              </q-item>
              <q-item v-if="!p.items.length"><q-item-section class="text-grey-6">{{ $tr('Відкритих критичних значень немає') }}</q-item-section></q-item>
            </q-list>

            <!-- Електронна черга -->
            <q-list v-else-if="p.code === 'QUEUE'" dense separator>
              <q-item v-for="s in p.items" :key="s.serviceId" :data-testid="'dispatchQueue-' + s.code">
                <q-item-section avatar><q-icon name="people" :color="sevColor(s.severity)" /></q-item-section>
                <q-item-section><q-item-label>{{ s.name }}</q-item-label><q-item-label caption>{{ $tr('очікують: {0} · викликано: {1}', [s.waiting, s.called]) }}<span v-if="s.cito"> · CITO: {{ s.cito }}</span></q-item-label></q-item-section>
                <q-item-section side><span :class="'text-' + sevColor(s.severity)">{{ $tr('{0} (норма {1} хв)', [duration(s.oldestWaitMinutes), s.slaMinutes]) }}</span></q-item-section>
              </q-item>
              <q-item v-if="!p.items.length"><q-item-section class="text-grey-6">{{ $tr('Черга порожня') }}</q-item-section></q-item>
            </q-list>
          </q-card-section>
        </q-card>
      </div>
    </div>

    <!-- Налаштування панелей (адміністратор) -->
    <q-dialog v-model="settingsOpen" persistent>
      <q-card style="min-width: 760px; max-width: 95vw" data-guide-id="dispatch-settings-dialog" data-testid="dispatchSettingsDialog">
        <q-card-section class="text-h6">{{ $tr('Налаштування диспетчерського посту') }}</q-card-section>
        <q-card-section class="q-pt-none">
          <div class="row q-col-gutter-sm q-mb-md">
            <div class="col-12 col-md-4"><q-input v-model.number="form.refreshSeconds" type="number" dense outlined :min="cfg.minRefreshSeconds" :max="cfg.maxRefreshSeconds" :label="$tr('Автооновлення, с')" :hint="($tr('від') + ' ') + cfg.minRefreshSeconds + (' ' + $tr('до') + ' ') + cfg.maxRefreshSeconds" data-guide-id="dispatch-cfg-refresh" /></div>
            <div class="col-6 col-md-4"><q-input v-model.number="form.defaultSlaHours" type="number" dense outlined :label="$tr('Строк виконання за замовчуванням, год')" data-guide-id="dispatch-cfg-sla" /></div>
            <div class="col-6 col-md-4"><q-input v-model.number="form.citoSlaHours" type="number" dense outlined :label="$tr('Строк CITO, год')" data-guide-id="dispatch-cfg-cito" /></div>
          </div>
          <q-markup-table dense flat bordered data-guide-id="dispatch-cfg-panels">
            <thead><tr><th>{{ $tr('Показувати') }}</th><th class="text-left">{{ $tr('Панель') }}</th><th>{{ $tr('Порядок') }}</th><th>{{ $tr('«Увага», хв') }}</th><th>{{ $tr('«Критично», хв') }}</th><th>{{ $tr('Рядків') }}</th></tr></thead>
            <tbody>
              <tr v-for="p in form.panels" :key="p.code">
                <td class="text-center"><q-toggle v-model="p.isEnabled" dense /></td>
                <td><q-input v-model="p.title" dense borderless :placeholder="p.defaultTitle" /></td>
                <td style="width: 80px"><q-input v-model.number="p.displayOrder" type="number" dense borderless /></td>
                <td style="width: 100px"><q-input v-model.number="p.warnMinutes" type="number" dense borderless /></td>
                <td style="width: 110px"><q-input v-model.number="p.critMinutes" type="number" dense borderless /></td>
                <td style="width: 80px"><q-input v-model.number="p.maxRows" type="number" dense borderless /></td>
              </tr>
            </tbody>
          </q-markup-table>
          <div class="text-caption text-grey-7 q-mt-sm">
            {{ $tr('Для «Прострочених» поріг «увага» — допустиме запізнення (хв) понад строк; для решти панелей пороги — вік запису або час очікування (хв).') }}
          </div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" data-guide-id="dispatch-cfg-save" data-testid="dispatchCfgSave" @click="saveSettings" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';
import { formatDateTime } from '../../utils/format';
import { flagMeta } from '../../utils/statuses';
import { API_BASE, getAccessToken } from '../../services/http';

const SAMPLE_LABELS = { PENDING: _tr('Очікують забору'), COLLECTED: _tr('Забрано'), IN_TRANSIT: _tr('В дорозі'), RECEIVED: _tr('Прийнято'), PROCESSING: _tr('В обробці'), STORED: _tr('Зберігання'), REJECTED: _tr('Відбраковано') };

export default {
  name: 'DispatchPost',
  mixins: [apiMixin],
  data () {
    return {
      board: { panels: [], summary: {}, refreshSeconds: 30 },
      auto: true,
      timer: null,
      hub: null,
      live: false,
      soon: null,
      generatedAt: null,
      settingsOpen: false,
      saving: false,
      cfg: { minRefreshSeconds: 10, maxRefreshSeconds: 60 },
      form: { refreshSeconds: 30, defaultSlaHours: 24, citoSlaHours: 2, panels: [] }
    };
  },
  computed: {
    /** Налаштування панелей і порогів — право DispatchConfigure */
    canConfigure () { return allows(this.$store.state.context.rights, 'DispatchConfigure'); },
    panels () { return this.board.panels || []; },
    summary () { return this.board.summary || {}; },
    refreshSeconds () { return this.board.refreshSeconds || 30; },
    updatedLabel () { return this.generatedAt ? formatDateTime(this.generatedAt) : '—'; }
  },
  created () { this.load(); this.connectHub(); },
  beforeDestroy () { this.stopTimer(); this.disconnectHub(); },
  methods: {
    flagLabel (flag) { return _tr(flagMeta(flag).label); },
    async load () {
      const res = await this.callApi(() => this.$api.dispatchBoard(), { silent: true });
      if (res) {
        this.board = res;
        this.generatedAt = res.generatedAt;
      }
      this.restartTimer();
    },
    /** Оновлення за сигналом сервера (SignalR); опитування за таймером лишається запасним, якщо з'єднання немає. */
    async connectHub () {
      try {
        const signalR = await import('@microsoft/signalr');
        const conn = new signalR.HubConnectionBuilder()
          .withUrl(API_BASE + '/hubs/dispatch', { accessTokenFactory: () => getAccessToken() || '' })
          .withAutomaticReconnect()
          .build();
        conn.on('boardChanged', () => { if (this.auto) this.reloadSoon(); });
        conn.onreconnected(() => { this.live = true; this.load(); });
        conn.onreconnecting(() => { this.live = false; this.restartTimer(); });
        conn.onclose(() => { this.live = false; this.restartTimer(); });
        await conn.start();
        if (this._destroyed) { conn.stop(); return; }
        this.hub = conn;
        this.live = true;
        this.stopTimer();
      } catch (e) {
        this.live = false;
        this.restartTimer();
      }
    },
    disconnectHub () { this._destroyed = true; if (this.hub) { this.hub.stop(); this.hub = null; } },
    reloadSoon () {
      if (this.soon) return;
      this.soon = setTimeout(() => { this.soon = null; this.load(); }, 300);
    },
    stopTimer () { if (this.timer) { clearTimeout(this.timer); this.timer = null; } },
    restartTimer () {
      this.stopTimer();
      if (this.auto && !this.live) this.timer = setTimeout(() => this.load(), this.refreshSeconds * 1000);
    },
    panelCols (p) { return p.code === 'STAGES' || p.code === 'ANALYZERS' ? 'col-12 col-lg-6' : 'col-12 col-md-6 col-lg-4'; },
    sevColor (s) { return s === 'crit' ? 'negative' : s === 'warn' ? 'warning' : 'positive'; },
    sevIcon (s) { return s === 'crit' ? 'error' : s === 'warn' ? 'warning' : 'check_circle'; },
    sampleLabel (s) { return SAMPLE_LABELS[s] || s; },
    duration (min) {
      const m = Math.max(0, Math.round(min || 0));
      if (m < 60) return _tr('{0} хв', [m]);
      const h = Math.floor(m / 60);
      return h < 48 ? _tr('{0} год {1} хв', [h, m % 60]) : _tr('{0} д {1} год', [Math.floor(h / 24), h % 24]);
    },
    async openSettings () {
      const c = await this.callApi(() => this.$api.dispatchConfig(), { loading: false });
      if (!c) return;
      this.cfg = { minRefreshSeconds: c.minRefreshSeconds, maxRefreshSeconds: c.maxRefreshSeconds };
      this.form = {
        refreshSeconds: c.refreshSeconds,
        defaultSlaHours: c.defaultSlaHours,
        citoSlaHours: c.citoSlaHours,
        panels: c.panels.map(p => ({ ...p, title: p.title === p.defaultTitle ? '' : p.title }))
      };
      this.settingsOpen = true;
    },
    async saveSettings () {
      this.saving = true;
      const f = this.form;
      const body = {
        refreshSeconds: f.refreshSeconds,
        defaultSlaHours: f.defaultSlaHours,
        citoSlaHours: f.citoSlaHours,
        panels: f.panels.map(p => ({ code: p.code, title: p.title || '', isEnabled: p.isEnabled, displayOrder: p.displayOrder, warnMinutes: p.warnMinutes, critMinutes: p.critMinutes, maxRows: p.maxRows }))
      };
      const res = await this.callApi(() => this.$api.saveDispatchConfig(body), { loading: false, success: _tr('Налаштування збережено') });
      this.saving = false;
      if (res) {
        this.settingsOpen = false;
        this.load();
      }
    }
  }
};
</script>

<style scoped>
.dispatch-card { height: 100%; border-left: 4px solid #9e9e9e; }
.dispatch-card.sev-ok { border-left-color: #21ba45; }
.dispatch-card.sev-warn { border-left-color: #f2c037; }
.dispatch-card.sev-crit { border-left-color: #c10015; }
.dispatch-body { max-height: 380px; overflow-y: auto; }
.stage-tile { border: 1px solid #e0e0e0; border-radius: 4px; text-align: center; padding: 4px; }
.stage-tile.sev-warn { background: #fff8e1; }
.stage-tile.sev-crit { background: #ffebee; }
</style>
