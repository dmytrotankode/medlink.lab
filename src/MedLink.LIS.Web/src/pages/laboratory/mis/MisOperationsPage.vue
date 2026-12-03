<template>
  <div data-testid="misOperationsPage">
    <page-header :title="$tr('Операції МІС')" icon="fas fa-hospital-user" :subtitle="$tr('Показники послуги, розклади призначень, критичні значення відділень, прилади без зв’язку')" :breadcrumbs="[{ label: $tr('Операції МІС') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm">
      <q-tab data-guide-id="misops-tab-preview" name="preview" icon="checklist" :label="$tr('Показники послуги')" />
      <q-tab data-guide-id="misops-tab-schedules" name="schedules" icon="event_repeat" :label="$tr('Розклади ({0})', [schedules.length])" />
      <q-tab data-guide-id="misops-tab-criticals" name="criticals" icon="warning" :label="$tr('Критичні ({0})', [criticals.unacknowledged || 0])" />
      <q-tab data-guide-id="misops-tab-offline" name="offline" icon="wifi_off" :label="$tr('Без зв’язку ({0})', [(offline.analyzers || []).length])" />
    </q-tabs>

    <div v-show="tab === 'preview'" class="medlink-card q-pa-md" data-testid="previewPanel">
      <div class="row q-gutter-sm items-center q-mb-sm">
        <q-input data-guide-id="misops-preview-code" v-model="pvCode" dense outlined :label="$tr('Код інтервенції')" style="min-width: 260px" @keyup.enter="preview" />
        <q-btn data-guide-id="misops-preview-run" unelevated color="primary" icon="search" :label="$tr('Показати склад')" :disable="!canPreview" @click="preview(true)" />
      </div>
      <template v-if="pv">
        <div class="text-subtitle2">{{ pv.name }} <q-badge :label="pv.modeLabel" color="grey-7" /></div>
        <q-markup-table dense flat bordered class="q-my-sm">
          <thead><tr><th>{{ $tr('Вибрано') }}</th><th class="text-left">{{ $tr('Показник') }}</th><th>{{ $tr('Обов.') }}</th><th>{{ $tr('Типовий') }}</th><th class="text-left">{{ $tr('Примітка') }}</th></tr></thead>
          <tbody>
            <tr v-for="i in pv.indicators" :key="i.code">
              <td class="text-center"><q-checkbox :value="chosen.includes(i.code)" dense :disable="i.locked" @input="toggle(i.code)" /></td>
              <td>{{ i.name }}<q-tooltip>{{ i.code }}</q-tooltip></td>
              <td class="text-center"><q-icon v-if="i.isRequired" name="lock" /></td>
              <td class="text-center"><q-icon v-if="i.isDefault" name="check" /></td>
              <td class="text-caption">{{ i.autoAddedLabel || (i.dependsOn.length ? ($tr('залежить від') + ' ') + i.dependsOn.join(', ') : '') }}</td>
            </tr>
          </tbody>
        </q-markup-table>
        <div data-guide-id="misops-preview-summary" class="text-body2">
          {{ $tr('Показників:') }} <b>{{ pv.summary.count }}</b> {{ $tr('· пробірок:') }} <b>{{ pv.summary.newTubes }}</b> {{ $tr('· орієнтовна вартість:') }} <b>{{ pv.summary.price != null ? pv.summary.price + (' ' + $tr('грн')) : '—' }}</b>
          <span v-if="pv.summary.priceRuleLabel" class="text-grey-7">({{ pv.summary.priceRuleLabel }})</span>
          <span v-if="pv.summary.preparation"> · <q-icon name="no_food" /> {{ pv.summary.preparation }}</span>
        </div>
        <q-banner v-for="(e, n) in pv.errors" :key="n" dense class="bg-red-1 text-negative q-mt-sm">{{ e.message }}</q-banner>
      </template>
    </div>

    <div v-show="tab === 'schedules'" class="medlink-card q-pa-sm" data-testid="schedulesPanel">
      <q-table :data="schedules" :columns="schColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 20 }" :no-data-label="$tr('Розкладів немає')">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right">
            <q-btn data-guide-id="misops-schedule-cancel" v-if="canCancel && props.row.status === 'ACTIVE'" flat dense size="sm" color="negative" icon="event_busy" :label="$tr('Скасувати')" @click="cancelSchedule(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>

    <div v-show="tab === 'criticals'" class="medlink-card q-pa-sm" data-testid="criticalsPanel">
      <div class="row q-gutter-sm items-center q-mb-sm">
        <q-input data-guide-id="misops-crit-dept" v-model="department" dense outlined clearable :label="$tr('Відділення')" style="min-width: 220px" @keyup.enter="loadCriticals" />
        <q-btn flat dense color="primary" icon="search" :label="$tr('Знайти')" @click="loadCriticals" />
        <q-space />
        <q-badge color="negative" :label="$tr('Без підтвердження: {0}', [criticals.unacknowledged || 0])" />
      </div>
      <q-table :data="criticals.items || []" :columns="critColumns" row-key="orderTestId" dense flat :pagination="{ rowsPerPage: 20 }" :no-data-label="$tr('Критичних значень немає')" />
    </div>

    <div v-show="tab === 'offline'" class="medlink-card q-pa-sm" data-testid="offlinePanel">
      <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Поріг: {0} хв · автопереназначення {1}', [offline.thresholdMinutes, offline.autoReroute ? $tr('увімкнено') : $tr('вимкнено')]) }}</div>
      <q-list bordered separator v-if="(offline.analyzers || []).length">
        <q-item v-for="a in offline.analyzers" :key="a.analyzerId">
          <q-item-section><q-item-label>{{ a.name }}</q-item-label><q-item-label caption>{{ $tr('без зв’язку {0} хв · у черзі {1} · можна переназначити {2}', [a.offlineMinutes, a.queued, a.movable]) }}</q-item-label></q-item-section>
        </q-item>
      </q-list>
      <div v-else class="text-grey-7">{{ $tr('Усі прилади на зв’язку') }}</div>
      <q-btn data-guide-id="misops-offline-run" class="q-mt-sm" unelevated color="primary" icon="alt_route" :label="$tr('Переназначити на online-прилади')" :disable="!canReroute || !(offline.analyzers || []).length" @click="runOffline" />
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

export default {
  name: 'MisOperationsPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'preview', pvCode: '', pv: null, chosen: [], schedules: [], criticals: {}, department: '', offline: {},
      schColumns: [
        { name: 'ref', label: _tr('Направлення'), field: r => r.referralNumber || r.misReferralId, align: 'left' },
        { name: 'status', label: _tr('Стан'), field: 'statusLabel', align: 'left' },
        { name: 'first', label: _tr('Перше виконання'), field: r => this.$options.filters.datetime(r.firstAt), align: 'left' },
        { name: 'every', label: _tr('Крок, год'), field: 'intervalHours' },
        { name: 'count', label: _tr('Разів'), field: 'count' },
        { name: 'done', label: _tr('Створено'), field: r => _tr('{0} з {1}', [r.created || 0, r.count]) },
        { name: 'actions', label: '', field: 'id' }
      ],
      critColumns: [
        { name: 'order', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'dept', label: _tr('Відділення'), field: r => [r.department, r.ward, r.bed].filter(Boolean).join(' / '), align: 'left' },
        { name: 'test', label: _tr('Показник'), field: r => `${r.testCode} ${r.value} ${r.unit || ''}`, align: 'left' },
        { name: 'at', label: _tr('Час'), field: r => this.$options.filters.datetime(r.at), align: 'left' },
        { name: 'ack', label: _tr('Підтверджено'), field: r => (r.acknowledged ? _tr('так') : _tr('ні')), align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canPreview () { return allows(this.rights, 'MisServiceCatalogRead'); },
    canCancel () { return allows(this.rights, 'MisReferralCancel'); },
    canReroute () { return allows(this.rights, 'AnalyzerQueueReroute'); }
  },
  created () { this.load(); },
  methods: {
    async load () {
      await this.callApi(async () => {
        const [s, o] = await Promise.all([this.$api.misSchedules({}), this.$api.routingOffline()]);
        this.schedules = Array.isArray(s) ? s : (s.items || []); this.offline = o;
      });
      this.loadCriticals();
      this.preloadPreview();
    },
    // екран відкривається з уже показаним складом першої послуги каталогу: код вводити не потрібно
    async preloadPreview () {
      if (this.pvCode || !this.canPreview) return;
      const cat = await this.callApi(() => this.$api.misCatalog(), { silent: true });
      const list = (cat && cat.services) || [];
      const first = list.find(x => x.orderable && x.showSelection && !x.isPathology) || list.find(x => x.orderable) || list[0];
      if (!first || this.pvCode) return;
      this.pvCode = first.interventionCode;
      this.preview(true);
    },
    async loadCriticals () {
      const c = await this.callApi(() => this.$api.misDepartmentCriticals({ department: this.department }), { silent: true });
      if (c) this.criticals = c;
    },
    toggle (code) { this.chosen = this.chosen.includes(code) ? this.chosen.filter(x => x !== code) : [...this.chosen, code]; this.preview(false); },
    async preview (reset) {
      const r = await this.callApi(() => this.$api.misSelectionPreview(this.pvCode, reset === true ? [] : this.chosen));
      if (!r) return;
      this.pv = r;
      if (reset === true) this.chosen = r.indicators.filter(i => i.selected).map(i => i.code);
    },
    cancelSchedule (row) {
      this.$q.dialog({ title: _tr('Скасувати розклад?'), message: _tr('Майбутні виконання буде скасовано, створені замовлення до початку роботи — теж.'), prompt: { model: '', type: 'text', label: _tr('Причина') }, cancel: _tr('Ні'), ok: _tr('Скасувати розклад') })
        .onOk(async reason => { if (await this.callApi(() => this.$api.cancelMisSchedule(row.id, reason), { success: _tr('Розклад скасовано') })) this.load(); });
    },
    runOffline () {
      this.$q.dialog({ title: _tr('Переназначити черги?'), message: _tr('Тести з черг приладів без зв’язку буде переназначено лише на прилади, що на зв’язку.'), cancel: _tr('Ні'), ok: _tr('Переназначити') })
        .onOk(async () => { const r = await this.callApi(() => this.$api.runRoutingOffline(), { success: _tr('Черги переназначено') }); if (r) this.load(); });
    }
  }
};
</script>
