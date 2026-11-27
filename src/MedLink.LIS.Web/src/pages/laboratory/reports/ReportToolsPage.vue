<!--
  Видача й автоматизація звітів (потік «звіти»): пакетна видача бланків і акти передачі (FR-TND-018), автовідправка лікарям та організаціям (FR-TND-030),
  конструктор звітів і розклад (FR-RPT-009/010), конфігуратор етикеток (FR-PRN-004).
-->
<template>
  <div data-testid="reportToolsPage">
    <page-header :title="t('Видача й автоматизація звітів')" icon="fas fa-print" :subtitle="t('Пакетний друк бланків, автовідправка, конструктор звітів, розклад, етикетки')" :breadcrumbs="[{ label: t('Видача й автоматизація звітів') }]" />
    <q-tabs v-model="tab" dense align="left" class="text-primary q-mb-sm" active-color="primary" indicator-color="primary" data-guide-id="rt-tabs">
      <q-tab v-if="can('ReportBatchIssue')" name="batch" :label="t('Пакетна видача')" data-guide-id="rt-tab-batch" />
      <q-tab v-if="can('ReportDeliverySettings')" name="delivery" :label="t('Автовідправка')" data-guide-id="rt-tab-delivery" />
      <q-tab v-if="can('ReportsRead')" name="designer" :label="t('Конструктор звітів')" data-guide-id="rt-tab-designer" />
      <q-tab v-if="can('ReportSchedules')" name="schedules" :label="t('Розклад')" data-guide-id="rt-tab-schedules" />
      <q-tab v-if="can('LabelTemplates')" name="labels" :label="t('Етикетки')" data-guide-id="rt-tab-labels" />
    </q-tabs>
    <q-tab-panels v-model="tab" animated keep-alive>
      <q-tab-panel name="batch" class="q-pa-none"><batch-issue-panel /></q-tab-panel>
      <q-tab-panel name="delivery" class="q-pa-none"><delivery-settings-panel /></q-tab-panel>
      <q-tab-panel name="designer" class="q-pa-none"><report-designer-panel /></q-tab-panel>
      <q-tab-panel name="schedules" class="q-pa-none"><report-schedules-panel /></q-tab-panel>
      <q-tab-panel name="labels" class="q-pa-none"><label-designer-panel /></q-tab-panel>
    </q-tab-panels>
  </div>
</template>

<script>
import BatchIssuePanel from './BatchIssuePanel.vue';
import DeliverySettingsPanel from './DeliverySettingsPanel.vue';
import ReportDesignerPanel from './ReportDesignerPanel.vue';
import ReportSchedulesPanel from './ReportSchedulesPanel.vue';
import LabelDesignerPanel from './LabelDesignerPanel.vue';
import { allows } from '../../../utils/resultRules';

const t = (text, args = []) => String(text).replace(/\{(\d+)\}/g, (m, i) => (args[i] != null ? args[i] : ''));

export default {
  name: 'ReportToolsPage',
  components: { BatchIssuePanel, DeliverySettingsPanel, ReportDesignerPanel, ReportSchedulesPanel, LabelDesignerPanel },
  data () { return { tab: this.$route.query.tab || 'batch' }; },
  computed: { rights () { return this.$store.state.context.rights; } },
  created () {
    // перша доступна вкладка за правами профілю
    const order = [['batch', 'ReportBatchIssue'], ['delivery', 'ReportDeliverySettings'], ['designer', 'ReportsRead'], ['schedules', 'ReportSchedules'], ['labels', 'LabelTemplates']];
    if (!order.some(([name, op]) => name === this.tab && this.can(op))) { const first = order.find(([, op]) => this.can(op)); if (first) this.tab = first[0]; }
  },
  methods: { t, can (op) { return allows(this.rights, op); } }
};
</script>
