<template>
  <div class="q-pa-md" data-testid="resultAccessPage">
    <page-header :title="$tr('Журнал доступу до результатів')" icon="fas fa-user-secret" :subtitle="$tr('Конфіденційні й кодовані дослідження: видача за кодом і PIN, перегляди, друк і вивантаження результатів (FR-GAP-004, FR-GAP-005)')" :breadcrumbs="[{ label: $tr('Журнал доступу до результатів') }]" />
    <div v-if="canIssue" class="medlink-card q-pa-sm q-mb-sm" data-guide-id="al-issue">
      <div class="text-subtitle2 q-mb-xs">{{ $tr('Видача кодованого результату за PIN') }}</div>
      <div class="row q-col-gutter-sm items-center">
        <div class="col-6 col-md-3"><q-input v-model="issue.code" dense outlined :label="$tr('Код (з талона)')" data-testid="alCode" /></div>
        <div class="col-6 col-md-2"><q-input v-model="issue.pin" dense outlined mask="######" label="PIN" data-testid="alPin" /></div>
        <div class="col-12 col-md-7 row q-gutter-xs">
          <q-btn unelevated color="primary" icon="lock_open" :label="$tr('Видати')" :disable="!issue.code || !issue.pin" data-testid="alIssue" @click="issueResult" />
          <q-btn v-if="canReset" outline color="primary" icon="vpn_key" :label="$tr('Новий PIN для направлення…')" @click="resetPin" />
        </div>
      </div>
      <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('Після 5 невдалих спроб видачу заблоковано до відновлення PIN лікарем-лаборантом. Видача можлива один раз.') }}</div>
    </div>
    <template v-if="canLog">
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center" data-guide-id="al-filters">
      <div class="col-6 col-md-2"><q-input v-model="filter.from" type="date" dense outlined stack-label :label="$tr('З')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filter.to" type="date" dense outlined stack-label :label="$tr('По')" @input="load" /></div>
      <div class="col-6 col-md-3"><q-select v-model="filter.action" :options="actions" emit-value map-options clearable dense outlined :label="$tr('Дія')" @input="load" /></div>
      <div class="col-6 col-md-2"><q-toggle v-model="filter.confidentialOnly" dense :label="$tr('Лише конфіденційні')" @input="load" /></div>
      <div class="col-12 col-md-3 row justify-end">
        <q-btn v-for="f in ['xlsx', 'pdf']" :key="f" flat dense color="primary" :label="f.toUpperCase()" @click="exportAs(f)" />
      </div>
    </div>
    <div class="medlink-card" data-guide-id="al-table">
      <q-markup-table flat dense>
        <thead><tr><th v-for="c in columns" :key="c.key" class="text-left">{{ c.title || c.label || c.key }}</th></tr></thead>
        <tbody>
          <tr v-for="(r, i) in rows" :key="i"><td v-for="c in columns" :key="c.key">{{ r[c.key] }}</td></tr>
          <tr v-if="!rows.length"><td :colspan="columns.length || 1" class="text-grey-6">{{ $tr('Записів немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>
    </template>
    <q-dialog v-model="htmlOpen"><q-card style="min-width: 700px; max-width: 95vw"><q-card-section><div v-html="html" /></q-card-section><q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions></q-card></q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { downloadBlob } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';


export default {
  name: 'ResultAccessLogPage',
  mixins: [apiMixin],
  data () {
    return {
      issue: { code: '', pin: '' }, filter: { from: null, to: null, action: null, confidentialOnly: false }, columns: [], rows: [], html: '', htmlOpen: false,
      actions: [{ label: _tr('Перегляд'), value: 'VIEW' }, { label: _tr('Друк'), value: 'PRINT' }, { label: _tr('Вивантаження'), value: 'EXPORT' }, { label: _tr('Видача'), value: 'ISSUE' }]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canIssue () { return allows(this.rights, 'ConfidentialResultsIssue'); },
    canReset () { return allows(this.rights, 'ConfidentialResultsRead'); },
    canLog () { return allows(this.rights, 'ResultAccessLogRead'); }
  },
  created () { if (this.canLog) this.load(); },
  methods: {
    async load () {
      const t = await this.callApi(() => this.$api.resultAccessReport(this.filter));
      this.columns = (t && t.columns) || []; this.rows = (t && t.rows) || [];
    },
    async exportAs (f) { downloadBlob(await this.$api.resultAccessReport(this.filter, f), `access-log.${f}`); },
    async issueResult () {
      const html = await this.callApi(() => this.$api.confidentialIssue({ code: this.issue.code, pin: this.issue.pin }), { success: _tr('Результат видано') });
      if (html) { this.html = html; this.htmlOpen = true; this.issue.pin = ''; if (this.canLog) this.load(); }
    },
    resetPin () {
      this.$q.dialog({ title: _tr('Новий PIN'), message: _tr('Ідентифікатор направлення'), prompt: { model: '', type: 'text' }, cancel: true }).onOk(async id => {
        const r = await this.callApi(() => this.$api.anonymousPinReset(id, _tr('Втрата PIN')));
        if (r) this.$q.dialog({ title: _tr('Новий PIN показується один раз'), message: `PIN: ${r.pin}` });
      });
    }
  }
};
</script>
