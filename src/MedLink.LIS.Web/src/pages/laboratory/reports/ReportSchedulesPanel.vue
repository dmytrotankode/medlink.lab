<template>
  <div class="medlink-card">
    <div class="medlink-card__title">
      <span>{{ t('Розклад відправки звітів на пошту') }}</span>
      <q-btn dense unelevated color="primary" icon="add" :label="t('Додати')" data-guide-id="rs-add" data-testid="rsAdd" @click="open(null)" />
    </div>
    <q-markup-table flat dense>
      <thead><tr><th class="text-left">{{ t('Назва') }}</th><th class="text-left">{{ t('Звіт') }}</th><th class="text-left">{{ t('Періодичність') }}</th><th class="text-left">{{ t('Отримувачі') }}</th><th class="text-left">{{ t('Наступний запуск') }}</th><th class="text-left">{{ t('Останній результат') }}</th><th /></tr></thead>
      <tbody>
        <tr v-for="s in items" :key="s.id">
          <td>{{ s.name }}</td><td>{{ reportLabel(s.reportType) }}</td><td>{{ freqText(s) }}</td><td>{{ s.emails }}</td><td>{{ dt(s.nextRunAt) }}</td><td>{{ s.lastStatus || '—' }}<span v-if="s.lastError" class="text-negative"> · {{ s.lastError }}</span></td>
          <td class="text-right"><q-btn flat dense icon="send" color="primary" @click="runNow(s)"><q-tooltip>{{ t('Надіслати зараз') }}</q-tooltip></q-btn><q-btn flat dense icon="edit" @click="open(s)" /><q-btn flat dense icon="delete" color="negative" @click="remove(s)" /></td>
        </tr>
        <tr v-if="!items.length"><td colspan="7" class="text-grey-6">{{ t('Розкладів ще немає') }}</td></tr>
      </tbody>
    </q-markup-table>
    <q-dialog v-model="dlg">
      <q-card style="min-width: 520px" data-guide-id="rs-dialog">
        <q-card-section class="text-h6">{{ form.id ? t('Розклад') : t('Новий розклад') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="form.name" dense outlined :label="t('Назва *')" />
          <q-select v-model="form.reportType" :options="reportOptions" emit-value map-options dense outlined :label="t('Звіт *')" />
          <q-select v-model="form.period" :options="periodOptions" emit-value map-options dense outlined :label="t('За який період')" />
          <q-select v-model="form.frequency" :options="freqOptions" emit-value map-options dense outlined :label="t('Як часто')" />
          <q-input v-model="form.atTime" dense outlined mask="##:##" :label="t('О котрій (ГГ:ХХ, UTC)')" />
          <q-select v-if="form.frequency === 'WEEKLY'" v-model="form.dayOfWeek" :options="[1, 2, 3, 4, 5, 6, 0]" dense outlined :label="t('День тижня (1 = понеділок)')" />
          <q-input v-if="form.frequency === 'MONTHLY'" v-model.number="form.dayOfMonth" type="number" dense outlined :label="t('День місяця')" />
          <q-input v-model="form.emails" dense outlined :label="t('Отримувачі (e-mail через кому) *')" />
          <q-select v-model="form.format" :options="['xlsx', 'pdf', 'csv', 'docx']" dense outlined :label="t('Формат вкладення')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="t('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="t('Зберегти')" data-testid="rsSave" @click="save" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDateTime } from '../../../utils/format';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'ReportSchedulesPanel',
  mixins: [apiMixin],
  data () {
    return {
      items: [], custom: [], dlg: false, form: this.blank(),
      freqOptions: [{ label: t('Щодня'), value: 'DAILY' }, { label: t('Щотижня'), value: 'WEEKLY' }, { label: t('Щомісяця'), value: 'MONTHLY' }],
      periodOptions: [{ label: t('Попередня доба'), value: '1' }, { label: t('Останні 7 днів'), value: '7' }, { label: t('Останні 30 днів'), value: '30' }, { label: t('Попередній місяць'), value: 'month' }],
      builtin: [{ label: t('Управлінський звіт'), value: 'management' }, { label: t('Критичні значення: сповіщення лікарів'), value: 'critical-notify' }, { label: t('Якість і фінанси (місяць до місяця)'), value: 'quality-finance' }, { label: t('НСЗУ: пакети медичних гарантій'), value: 'nszu' }, { label: t('Форма МОЗ-Л1: обсяги за підрозділами'), value: 'moh-volume' }, { label: t('Форма МОЗ-Л2: за період'), value: 'moh-period' }, { label: t('Форма МОЗ-Л3: за контрагентом'), value: 'moh-payer' }]
    };
  },
  computed: {
    reportOptions () { return this.builtin.concat(this.custom.map(c => ({ label: (t('Мій звіт:') + ' ') + c.name, value: 'custom:' + c.id }))); }
  },
  created () { this.load(); },
  methods: {
    t,
    dt (v) { return v ? formatDateTime(v) : '—'; },
    blank () { return { id: null, name: '', reportType: 'management', period: '7', frequency: 'DAILY', atTime: '07:00', dayOfWeek: 1, dayOfMonth: 1, emails: '', format: 'xlsx' }; },
    reportLabel (t) { return (this.reportOptions.find(o => o.value === t) || { label: t }).label; },
    freqText (s) { return (this.freqOptions.find(o => o.value === s.frequency) || {}).label + ' ' + t('о {0}', [s.atTime]); },
    async load () {
      this.items = (await this.callApi(() => this.$api.reportSchedules())) || [];
      try { this.custom = (await this.$api.designerReports()) || []; } catch (e) { this.custom = []; }
    },
    open (s) {
      if (!s) { this.form = this.blank(); } else {
        const p = s.params || {};
        this.form = { ...this.blank(), ...s, period: p.previousMonth ? 'month' : String(p.periodDays || 7) };
      }
      this.dlg = true;
    },
    async save () {
      const f = this.form;
      const params = f.period === 'month' ? { previousMonth: true } : { periodDays: Number(f.period) };
      const body = { name: f.name, reportType: f.reportType, params, frequency: f.frequency, atTime: f.atTime, dayOfWeek: f.dayOfWeek, dayOfMonth: f.dayOfMonth, emails: f.emails, format: f.format };
      const r = await this.callApi(() => this.$api.saveReportSchedule(f.id, body), { success: t('Розклад збережено') });
      if (r) { this.dlg = false; this.load(); }
    },
    remove (s) { this.$q.dialog({ title: t('Видалити розклад?'), cancel: true }).onOk(async () => { await this.callApi(() => this.$api.deleteReportSchedule(s.id)); this.load(); }); },
    async runNow (s) {
      const r = await this.callApi(() => this.$api.runReportSchedule(s.id));
      if (r) this.$q.notify({ type: r.status === 'SENT' ? 'positive' : 'warning', message: r.status === 'NOT_CONFIGURED' ? t('Поштову скриньку лабораторії не налаштовано') : t('Результат: {0}, рядків: {1}', [r.status, r.rows]) });
      this.load();
    }
  }
};
</script>
