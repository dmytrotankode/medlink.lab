<template>
  <q-dialog :value="value" no-backdrop-dismiss @input="$emit('input', $event)" @show="init">
    <q-card style="min-width: 680px; max-width: 96vw" data-testid="regJournalEditDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="settings" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Журнал: {0}', [form.name]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-tabs v-model="tab" dense align="left" class="text-primary" no-caps>
        <q-tab name="numbering" :label="$tr('Нумерація')" data-testid="regTabNumbering" />
        <q-tab name="manual" :label="$tr('Ручне введення')" data-testid="regTabManual" />
        <q-tab name="print" :label="$tr('Друк')" data-testid="regTabPrint" />
      </q-tabs>
      <q-separator />
      <q-tab-panels v-model="tab" animated>
        <q-tab-panel name="numbering" class="q-gutter-y-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="form.name" outlined dense :label="$tr('Назва')" /></div>
            <div class="col-6"><q-input v-model="form.numberMask" outlined dense :label="$tr('Маска номера')" data-testid="regEditMask" /></div>
            <div class="col-6"><q-select v-model="form.resetPeriod" outlined dense emit-value map-options :options="resetOptions" :label="$tr('Обнулення')" data-testid="regEditReset" /></div>
            <div class="col-6"><q-select v-model="form.assignOn" outlined dense emit-value map-options :options="assignOptions" :label="$tr('Присвоювати номер')" data-testid="regEditAssignOn" /></div>
          </div>
          <div class="text-body2" data-testid="regEditNext">{{ $tr('Наступний номер') }}: <b class="mono">{{ next && next.nextNumber }}</b><span v-if="next && next.lastNumber" class="text-grey-7"> · {{ $tr('останній') }}: {{ next.lastNumber }}</span></div>
          <q-separator class="q-my-sm" />
          <div class="text-subtitle2">{{ $tr('Почати з номера') }}</div>
          <div class="row q-col-gutter-sm items-start">
            <div class="col-3"><q-input v-model="start.periodKey" outlined dense :label="$tr('Період')" data-testid="regStartPeriod" /></div>
            <div class="col-3"><q-input v-model.number="start.startValue" outlined dense type="number" :label="$tr('Перший номер') + ' *'" data-testid="regStartValue" /></div>
            <div class="col-4"><q-input v-model="start.reason" outlined dense :label="$tr('Причина') + ' *'" data-testid="regStartReason" /></div>
            <div class="col-2"><q-btn outline color="primary" :label="$tr('Застосувати')" no-caps class="full-width" :loading="saving" :disable="!start.startValue || !start.reason" data-testid="regStartApply" @click="applyStart" /></div>
          </div>
        </q-tab-panel>
        <q-tab-panel name="manual" class="q-gutter-y-sm">
          <q-toggle v-model="form.allowManual" :label="$tr('Дозволити ручний номер')" data-testid="regEditAllowManual" />
          <q-input v-model="form.manualPattern" outlined dense :label="$tr('Формат ручного номера')" />
          <q-input v-model.number="form.backdateMaxHours" outlined dense type="number" :label="$tr('Фактичний час — не раніше ніж за, год')" />
          <q-select v-model="form.reuseFreed" outlined dense emit-value map-options :options="reuseOptions" :label="$tr('Звільнені номери')" data-testid="regEditReuse" />
        </q-tab-panel>
        <q-tab-panel name="print">
          <q-list dense bordered separator data-testid="regEditColumns">
            <q-item v-for="(c, i) in columns" :key="c.key" dense>
              <q-item-section side><q-checkbox v-model="c.on" dense /></q-item-section>
              <q-item-section>{{ c.title }}</q-item-section>
              <q-item-section side class="row no-wrap">
                <q-btn flat dense round size="sm" icon="arrow_upward" :disable="i === 0" @click="move(i, -1)" />
                <q-btn flat dense round size="sm" icon="arrow_downward" :disable="i === columns.length - 1" @click="move(i, 1)" />
              </q-item-section>
            </q-item>
          </q-list>
        </q-tab-panel>
      </q-tab-panels>
      <div v-if="error" class="text-negative q-px-md" data-testid="regEditError">{{ error }}</div>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="primary" :label="$tr('Зберегти')" :loading="saving" data-testid="regEditSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import regNumberApi from '../../services/regNumberApi';

/** Налаштування журналу: нумерація, момент присвоєння, «почати з номера», ручне введення, графи друку. */
export default {
  name: 'RegJournalEditDialog',
  props: { value: Boolean, journal: { type: Object, default: null } },
  data () { return { tab: 'numbering', form: {}, columns: [], next: null, start: { periodKey: '', startValue: null, reason: '' }, saving: false, error: '' }; },
  computed: {
    resetOptions () { return [{ label: _tr('Щороку'), value: 'YEAR' }, { label: _tr('Щомісяця'), value: 'MONTH' }, { label: _tr('Щодня'), value: 'DAY' }, { label: _tr('Ніколи'), value: 'NEVER' }]; },
    assignOptions () { return [{ label: _tr('При створенні направлення'), value: 'ORDER_CREATED' }, { label: _tr('При розподілі на аналізатор'), value: 'DISTRIBUTED' }, { label: _tr('При прийомі проби'), value: 'SAMPLE_RECEIVED' }, { label: _tr('При взятті в роботу'), value: 'WORK_STARTED' }]; },
    reuseOptions () { return [{ label: _tr('Лише вручну з підтвердженням'), value: 'MANUAL_CONFIRM' }, { label: _tr('Не використовувати'), value: 'NEVER' }]; }
  },
  methods: {
    async init () {
      const j = this.journal || {};
      this.tab = 'numbering'; this.error = '';
      this.form = { code: j.code, name: j.name, kind: j.kind, labSectionId: j.labSectionId, numberMask: j.numberMask, resetPeriod: j.resetPeriod, formBasis: j.formBasis, isActive: j.isActive,
        assignOn: j.assignOn || 'ORDER_CREATED', allowManual: j.allowManual !== false, manualPattern: j.manualPattern || '', backdateMaxHours: j.backdateMaxHours || 720, reuseFreed: j.reuseFreed || 'MANUAL_CONFIRM' };
      const picked = j.printColumns || [];
      const all = j.availableColumns || [];
      this.columns = picked.map(k => all.find(a => a.key === k)).filter(Boolean).map(c => ({ ...c, on: true }))
        .concat(all.filter(a => !picked.includes(a.key)).map(c => ({ ...c, on: false })));
      this.start = { periodKey: String(new Date().getFullYear()), startValue: null, reason: '' };
      await this.loadNext();
    },
    async loadNext () { try { this.next = await regNumberApi.nextNumber(this.journal.id); if (this.next) this.start.periodKey = this.next.periodKey; } catch (e) { this.next = null; } },
    move (i, d) { const c = this.columns.splice(i, 1)[0]; this.columns.splice(i + d, 0, c); },
    async applyStart () {
      this.saving = true; this.error = '';
      try { this.next = await regNumberApi.startValue(this.journal.id, this.start); this.$q.notify({ type: 'positive', message: _tr('Нумерацію встановлено') }); } catch (e) { this.error = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    async save () {
      this.saving = true; this.error = '';
      try {
        const body = { ...this.form, printColumns: this.columns.filter(c => c.on).map(c => c.key) };
        const res = await this.$api.updateRegistrationJournal(this.journal.id, body);
        this.$emit('saved', res); this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    }
  }
};
</script>
