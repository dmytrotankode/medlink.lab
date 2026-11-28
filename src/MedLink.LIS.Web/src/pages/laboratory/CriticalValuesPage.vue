<!--
  FR-GAP-021 / FR-VAL-007: довідник критичних (панічних) значень із затвердженням завідувача і датою перегляду;
  FR-GAP-020: ланцюг ескалації некритичного оповіщення (старша медсестра → завідувач) і показники «час до повідомлення».
  Дію мають лише затверджені записи; зміна меж скидає затвердження.
-->
<template>
  <div data-testid="criticalValuesPage">
    <page-header :title="$tr('Критичні значення')" icon="fas fa-exclamation-triangle" :breadcrumbs="[{ label: $tr('Довідники') }, { label: $tr('Критичні значення') }]">
      <q-btn flat dense color="primary" icon="download" :label="$tr('Імпорт типового переліку')" class="q-mr-sm" :disable="!canManage" data-guide-id="crit-import" data-testid="critImport" @click="importDefaults">
        <q-tooltip>{{ $tr('K, глюкоза, HGB, тропонін, PLT, Na, iCa, INR — як незатверджені записи') }}</q-tooltip>
      </q-btn>
      <q-btn unelevated dense color="primary" icon="add" :label="$tr('Нове значення')" :disable="!canManage" data-guide-id="crit-new" data-testid="critNew" @click="openForm(null)" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />
    <q-banner v-if="pending" dense rounded class="bg-orange-1 text-grey-9 q-mb-md" data-testid="critPending">
      <template v-slot:avatar><q-icon name="rule" color="orange-8" /></template>
      {{ $tr('Очікують затвердження завідувача: {0}. До затвердження діють межі шарів норм.', [pending]) }}
    </q-banner>

    <div class="medlink-card q-mb-md">
      <q-markup-table flat dense data-guide-id="crit-table">
        <thead><tr><th class="text-left">{{ $tr('Показник') }}</th><th class="text-right">{{ $tr('Нижня межа') }}</th><th class="text-right">{{ $tr('Верхня межа') }}</th><th class="text-left">{{ $tr('Одиниці') }}</th><th class="text-left">{{ $tr('Джерело') }}</th><th class="text-left">{{ $tr('Затвердив') }}</th><th class="text-left">{{ $tr('Перегляд до') }}</th><th></th></tr></thead>
        <tbody>
          <tr v-for="v in items" :key="v.id" :data-testid="`crit-${v.testCode}`">
            <td>{{ v.testCode }} <span class="text-grey-7">{{ v.testName }}</span></td>
            <td class="text-right">{{ v.critLow === null ? '—' : v.critLow }}</td>
            <td class="text-right">{{ v.critHigh === null ? '—' : v.critHigh }}</td>
            <td>{{ v.unit }}</td>
            <td>{{ v.source || '—' }}</td>
            <td><q-badge v-if="v.isApproved" color="positive" :label="v.approvedBy || $tr('Затверджено')" /><q-badge v-else color="orange-8" :label="$tr('Не затверджено')" /></td>
            <td :class="{ 'text-negative text-weight-bold': v.reviewOverdue }">{{ v.reviewDueAt ? fmt(v.reviewDueAt) : '—' }}<q-icon v-if="v.reviewOverdue" name="schedule" class="q-ml-xs" /></td>
            <td class="text-right">
              <q-btn v-if="!v.isApproved || v.reviewOverdue" flat dense size="sm" color="positive" icon="verified" :label="$tr('Затвердити')" :disable="!canApprove" :data-testid="`critApprove-${v.testCode}`" @click="approve(v)"><q-tooltip>{{ canApprove ? $tr('Затвердити межі (перегляд через рік)') : $tr('Затверджує завідувач (адміністратор)') }}</q-tooltip></q-btn>
              <q-btn flat dense round size="sm" icon="edit" color="primary" :disable="!canManage" @click="openForm(v)" />
              <q-btn flat dense round size="sm" icon="delete" color="grey-7" :disable="!canManage" @click="remove(v)" />
            </td>
          </tr>
          <tr v-if="!items.length && !loading"><td colspan="8" class="text-grey-6">{{ $tr('Критичних значень ще немає — застосовуються межі шарів норм') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>

    <div class="medlink-card" data-guide-id="crit-chain" data-testid="critChain">
      <div class="text-subtitle1 text-weight-bold q-mb-xs">{{ $tr('Ланцюг ескалації некритичного оповіщення') }}</div>
      <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Якщо лікар не підтвердив повідомлення про критичний результат, система повідомляє наступну ланку. Порожній ланцюг — один рівень (адміністратори лабораторії).') }}</div>
      <div v-for="(s, i) in steps" :key="i" class="row q-col-gutter-sm items-center q-mb-xs" :data-testid="`critStep-${i}`">
        <div class="col-12 col-sm-4"><q-input v-model="s.title" dense outlined :label="$tr('Ланка')" maxlength="128" /></div>
        <div class="col-6 col-sm-2"><q-input v-model.number="s.afterMinutes" dense outlined type="number" min="1" max="1440" :label="$tr('Через, хв')" /></div>
        <div class="col-6 col-sm-4"><q-select v-model="s.employeeId" :options="employees" option-value="id" option-label="caption" emit-value map-options clearable dense outlined :label="$tr('Співробітник (порожньо — адміністратори)')" /></div>
        <div class="col-auto"><q-toggle v-model="s.isActive" dense /><q-btn flat dense round icon="delete" color="grey-7" @click="steps.splice(i, 1)" /></div>
      </div>
      <q-btn flat dense color="primary" icon="add" :label="$tr('Додати ланку')" :disable="!canEditChain || steps.length >= 5" data-testid="critStepAdd" @click="steps.push({ title: '', afterMinutes: 15, employeeId: null, isActive: true })" />
      <q-btn unelevated dense color="primary" icon="save" :label="$tr('Зберегти ланцюг')" class="q-ml-sm" :disable="!canEditChain" :loading="savingSteps" data-guide-id="crit-chain-save" data-testid="critStepsSave" @click="saveSteps" />
      <div v-if="report" class="q-mt-md text-caption" data-testid="critReport">
        {{ $tr('Звіт за період: повідомлень {0}, підтверджено {1}, у межах цілі ({2} хв) — {3}, ескальовано {4}.', [report.total, report.acknowledged, report.targetMinutes, report.withinTargetPct === null || report.withinTargetPct === undefined ? '—' : report.withinTargetPct + '%', report.escalated]) }}
      </div>
    </div>

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 480px; max-width: 96vw" data-testid="critForm">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ $tr('Критичне значення') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-input v-model="form.testCode" outlined dense :label="$tr('Код показника *')" :disable="!!form.id" data-testid="critTestCode" />
          <div class="row q-col-gutter-sm">
            <div class="col"><q-input v-model.number="form.critLow" outlined dense type="number" step="any" :label="$tr('Нижня межа')" data-testid="critLow" /></div>
            <div class="col"><q-input v-model.number="form.critHigh" outlined dense type="number" step="any" :label="$tr('Верхня межа')" data-testid="critHigh" /></div>
          </div>
          <q-input v-model="form.unit" outlined dense :label="$tr('Одиниці')" />
          <q-input v-model="form.source" outlined dense :label="$tr('Джерело (рішення завідувача, настанова)')" />
          <q-input v-model="form.note" outlined dense type="textarea" autogrow :label="$tr('Примітка')" />
          <div v-if="form.id" class="text-caption text-orange-9">{{ $tr('Зміна меж скине затвердження.') }}</div>
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="critSave" @click="save" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';
import { formatDateTime } from '../../utils/format';

export default {
  name: 'CriticalValuesPage',
  mixins: [apiMixin],
  data () { return { items: [], pending: 0, steps: [], employees: [], report: null, formOpen: false, form: {}, formError: '', saving: false, savingSteps: false }; },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'CriticalValueManage'); },
    canApprove () { return allows(this.$store.state.context.rights, 'CriticalValueApprove'); },
    canEditChain () { return allows(this.$store.state.context.rights, 'CriticalEscalationManage'); }
  },
  created () { this.load(); },
  methods: {
    fmt: formatDateTime,
    async load () {
      this.loading = true;
      try {
        const r = await this.$api.criticalValues(false);
        this.items = r.items; this.pending = r.pendingApproval;
        const chain = await this.$api.criticalEscalationSteps();
        this.steps = (chain.items || []).map(s => ({ title: s.title, afterMinutes: s.afterMinutes, employeeId: s.employeeId, isActive: s.isActive }));
        this.report = await this.$api.criticalAlertsReport({}).catch(() => null);
        if (!this.employees.length) this.employees = (await this.$api.getEmployees().catch(() => [])) || [];
      } catch (e) { this.notifyError(e); } finally { this.loading = false; }
    },
    openForm (v) {
      this.formError = '';
      this.form = v ? { id: v.id, testCode: v.testCode, critLow: v.critLow, critHigh: v.critHigh, unit: v.unit, source: v.source, note: v.note }
        : { testCode: '', critLow: null, critHigh: null, unit: '', source: '', note: '' };
      this.formOpen = true;
    },
    async save () {
      this.saving = true; this.formError = '';
      try {
        const body = { ...this.form, critLow: this.form.critLow === '' ? null : this.form.critLow, critHigh: this.form.critHigh === '' ? null : this.form.critHigh };
        await this.$api.criticalValueSave(this.form.id, body);
        this.formOpen = false; await this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Не вдалося зберегти'); } finally { this.saving = false; }
    },
    async approve (v) {
      try { await this.$api.criticalValueApprove(v.id); this.$q.notify({ type: 'positive', message: _tr('Межі {0} затверджено', [v.testCode]) }); await this.load(); } catch (e) { this.notifyError(e); }
    },
    remove (v) {
      this.$q.dialog({ title: _tr('Вилучити критичне значення'), message: _tr('Показник {0} знову користуватиметься межами шарів норм.', [v.testCode]), cancel: true }).onOk(async () => {
        try { await this.$api.criticalValueDelete(v.id); await this.load(); } catch (e) { this.notifyError(e); }
      });
    },
    async importDefaults () {
      try { const r = await this.$api.criticalValuesImportDefaults(); this.$q.notify({ type: 'info', message: _tr('Додано: {0}. Затвердіть записи, щоб вони почали діяти.', [r.added.length]) }); await this.load(); } catch (e) { this.notifyError(e); }
    },
    async saveSteps () {
      this.savingSteps = true;
      try { await this.$api.saveCriticalEscalationSteps(this.steps); this.$q.notify({ type: 'positive', message: _tr('Ланцюг ескалації збережено') }); await this.load(); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти ланцюг') }); } finally { this.savingSteps = false; }
    }
  }
};
</script>
