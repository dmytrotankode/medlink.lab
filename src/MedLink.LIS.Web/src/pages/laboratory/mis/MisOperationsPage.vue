<!--
  ТЗ 21.6–21.7, 23.2: операції МІС — вікно «Показники послуги» (FR-MIS-030…034), розклади планових призначень (FR-MIS-028),
  критичні значення стаціонару за відділенням (FR-MIS-027), прилади без зв’язку й переназначення черг (FR-RTE-010).
-->
<template>
  <div data-testid="misOperationsPage">
    <page-header title="Операції МІС" icon="fas fa-hospital-user" subtitle="Показники послуги, розклади призначень, критичні значення відділень, прилади без зв’язку" :breadcrumbs="[{ label: 'Операції МІС' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm">
      <q-tab data-guide-id="misops-tab-preview" name="preview" icon="checklist" label="Показники послуги" />
      <q-tab data-guide-id="misops-tab-schedules" name="schedules" icon="event_repeat" :label="`Розклади (${schedules.length})`" />
      <q-tab data-guide-id="misops-tab-criticals" name="criticals" icon="warning" :label="`Критичні (${criticals.unacknowledged || 0})`" />
      <q-tab data-guide-id="misops-tab-offline" name="offline" icon="wifi_off" :label="`Без зв’язку (${(offline.analyzers || []).length})`" />
    </q-tabs>

    <div v-show="tab === 'preview'" class="medlink-card q-pa-md" data-testid="previewPanel">
      <div class="row q-gutter-sm items-center q-mb-sm">
        <q-input data-guide-id="misops-preview-code" v-model="pvCode" dense outlined label="Код інтервенції" style="min-width: 260px" @keyup.enter="preview" />
        <q-btn data-guide-id="misops-preview-run" unelevated color="primary" icon="search" label="Показати склад" :disable="!canPreview" @click="preview(true)" />
      </div>
      <template v-if="pv">
        <div class="text-subtitle2">{{ pv.name }} <q-badge :label="pv.modeLabel" color="grey-7" /></div>
        <q-markup-table dense flat bordered class="q-my-sm">
          <thead><tr><th>Вибрано</th><th class="text-left">Показник</th><th>Обов.</th><th>Типовий</th><th class="text-left">Примітка</th></tr></thead>
          <tbody>
            <tr v-for="i in pv.indicators" :key="i.code">
              <td class="text-center"><q-checkbox :value="chosen.includes(i.code)" dense :disable="i.locked" @input="toggle(i.code)" /></td>
              <td><b>{{ i.code }}</b> {{ i.name }}</td>
              <td class="text-center"><q-icon v-if="i.isRequired" name="lock" /></td>
              <td class="text-center"><q-icon v-if="i.isDefault" name="check" /></td>
              <td class="text-caption">{{ i.autoAddedLabel || (i.dependsOn.length ? 'залежить від ' + i.dependsOn.join(', ') : '') }}</td>
            </tr>
          </tbody>
        </q-markup-table>
        <div data-guide-id="misops-preview-summary" class="text-body2">
          Показників: <b>{{ pv.summary.count }}</b> · пробірок: <b>{{ pv.summary.newTubes }}</b> · орієнтовна вартість: <b>{{ pv.summary.price != null ? pv.summary.price + ' грн' : '—' }}</b>
          <span v-if="pv.summary.priceRuleLabel" class="text-grey-7">({{ pv.summary.priceRuleLabel }})</span>
          <span v-if="pv.summary.preparation"> · <q-icon name="no_food" /> {{ pv.summary.preparation }}</span>
        </div>
        <q-banner v-for="(e, n) in pv.errors" :key="n" dense class="bg-red-1 text-negative q-mt-sm">{{ e.message }}</q-banner>
      </template>
    </div>

    <div v-show="tab === 'schedules'" class="medlink-card q-pa-sm" data-testid="schedulesPanel">
      <q-table :data="schedules" :columns="schColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 20 }" no-data-label="Розкладів немає">
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right">
            <q-btn data-guide-id="misops-schedule-cancel" v-if="canCancel && props.row.status === 'ACTIVE'" flat dense size="sm" color="negative" icon="event_busy" label="Скасувати" @click="cancelSchedule(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>

    <div v-show="tab === 'criticals'" class="medlink-card q-pa-sm" data-testid="criticalsPanel">
      <div class="row q-gutter-sm items-center q-mb-sm">
        <q-input data-guide-id="misops-crit-dept" v-model="department" dense outlined clearable label="Відділення" style="min-width: 220px" @keyup.enter="loadCriticals" />
        <q-btn flat dense color="primary" icon="search" label="Знайти" @click="loadCriticals" />
        <q-space />
        <q-badge color="negative" :label="`Без підтвердження: ${criticals.unacknowledged || 0}`" />
      </div>
      <q-table :data="criticals.items || []" :columns="critColumns" row-key="orderTestId" dense flat :pagination="{ rowsPerPage: 20 }" no-data-label="Критичних значень немає" />
    </div>

    <div v-show="tab === 'offline'" class="medlink-card q-pa-sm" data-testid="offlinePanel">
      <div class="text-caption text-grey-7 q-mb-sm">Поріг: {{ offline.thresholdMinutes }} хв · автопереназначення {{ offline.autoReroute ? 'увімкнено' : 'вимкнено' }}</div>
      <q-list bordered separator v-if="(offline.analyzers || []).length">
        <q-item v-for="a in offline.analyzers" :key="a.analyzerId">
          <q-item-section><q-item-label>{{ a.name }}</q-item-label><q-item-label caption>без зв’язку {{ a.offlineMinutes }} хв · у черзі {{ a.queued }} · можна переназначити {{ a.movable }}</q-item-label></q-item-section>
        </q-item>
      </q-list>
      <div v-else class="text-grey-7">Усі прилади на зв’язку</div>
      <q-btn data-guide-id="misops-offline-run" class="q-mt-sm" unelevated color="primary" icon="alt_route" label="Переназначити на online-прилади" :disable="!canReroute || !(offline.analyzers || []).length" @click="runOffline" />
    </div>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

export default {
  name: 'MisOperationsPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'preview', pvCode: 'DEMO-LAB-CBC', pv: null, chosen: [], schedules: [], criticals: {}, department: '', offline: {},
      schColumns: [
        { name: 'ref', label: 'Направлення', field: r => r.referralNumber || r.misReferralId, align: 'left' },
        { name: 'status', label: 'Стан', field: 'statusLabel', align: 'left' },
        { name: 'first', label: 'Перше виконання', field: r => this.$options.filters.datetime(r.firstAt), align: 'left' },
        { name: 'every', label: 'Крок, год', field: 'intervalHours' },
        { name: 'count', label: 'Разів', field: 'count' },
        { name: 'done', label: 'Створено', field: r => `${r.created || 0} з ${r.count}` },
        { name: 'actions', label: '', field: 'id' }
      ],
      critColumns: [
        { name: 'order', label: 'Замовлення', field: 'orderNumber', align: 'left' },
        { name: 'patient', label: 'Пацієнт', field: 'patientName', align: 'left' },
        { name: 'dept', label: 'Відділення', field: r => [r.department, r.ward, r.bed].filter(Boolean).join(' / '), align: 'left' },
        { name: 'test', label: 'Показник', field: r => `${r.testCode} ${r.value} ${r.unit || ''}`, align: 'left' },
        { name: 'at', label: 'Час', field: r => this.$options.filters.datetime(r.at), align: 'left' },
        { name: 'ack', label: 'Підтверджено', field: r => (r.acknowledged ? 'так' : 'ні'), align: 'left' }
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
      this.$q.dialog({ title: 'Скасувати розклад?', message: 'Майбутні виконання буде скасовано, створені замовлення до початку роботи — теж.', prompt: { model: '', type: 'text', label: 'Причина' }, cancel: 'Ні', ok: 'Скасувати розклад' })
        .onOk(async reason => { if (await this.callApi(() => this.$api.cancelMisSchedule(row.id, reason), { success: 'Розклад скасовано' })) this.load(); });
    },
    runOffline () {
      this.$q.dialog({ title: 'Переназначити черги?', message: 'Тести з черг приладів без зв’язку буде переназначено лише на прилади, що на зв’язку.', cancel: 'Ні', ok: 'Переназначити' })
        .onOk(async () => { const r = await this.callApi(() => this.$api.runRoutingOffline(), { success: 'Черги переназначено' }); if (r) this.load(); });
    }
  }
};
</script>
