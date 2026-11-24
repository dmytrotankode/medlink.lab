<template>
  <div data-guide-id="finance-page" class="finance-page" data-testid="financePage">
    <page-header title="Фінанси і взаєморозрахунки" icon="fas fa-coins" subtitle="Погодження страхової, каса і РРО, фінансові звіти, рахунки зовнішніх лабораторій" :breadcrumbs="[{ label: 'Фінанси' }]" />

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary">
      <q-tab data-guide-id="finance-tab-preauth" v-if="canPreauth" name="preauth" icon="verified" label="Погодження страхової" data-testid="tab-preauth" />
      <q-tab data-guide-id="finance-tab-cash" v-if="canCash" name="cash" icon="point_of_sale" label="Каса і зміни" data-testid="tab-cash" />
      <q-tab data-guide-id="finance-tab-reports" v-if="canReports" name="reports" icon="assessment" label="Фінансові звіти" data-testid="tab-reports" />
      <q-tab data-guide-id="finance-tab-settlements" v-if="canSettlements" name="settlements" icon="receipt_long" label="Рахунки лабораторій" data-testid="tab-settlements" />
      <q-tab data-guide-id="finance-tab-quality" v-if="canSettlements" name="quality" icon="rule" label="Якість партнерів" data-testid="tab-quality" />
    </q-tabs>

    <div class="q-mt-sm">
      <preauth-tab v-if="canPreauth" v-show="tab === 'preauth'" />
      <cash-tab v-if="canCash" v-show="tab === 'cash'" />
      <reports-tab v-if="canReports" v-show="tab === 'reports'" />
      <settlements-tab v-if="canSettlements" v-show="tab === 'settlements'" />
      <partner-quality-tab v-if="canSettlements" v-show="tab === 'quality'" />
    </div>
  </div>
</template>

<script>
import { getOperationAccessLevel } from '../../../services/securityService';
import PreauthTab from './PreauthTab.vue';
import CashTab from './CashTab.vue';
import ReportsTab from './ReportsTab.vue';
import SettlementsTab from './SettlementsTab.vue';
import PartnerQualityTab from './PartnerQualityTab.vue';

const TABS = ['preauth', 'cash', 'reports', 'settlements', 'quality'];

export default {
  name: 'FinancePage',
  components: { PreauthTab, CashTab, ReportsTab, SettlementsTab, PartnerQualityTab },
  data () { return { tab: 'preauth' }; },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canPreauth () { return getOperationAccessLevel(this.rights, 'PreauthRead') > 0; },
    canCash () { return getOperationAccessLevel(this.rights, 'CashRead') > 0; },
    canReports () { return getOperationAccessLevel(this.rights, 'FinanceReportsRead') > 0; },
    canSettlements () { return getOperationAccessLevel(this.rights, 'PerformerSettlementsRead') > 0; },
    allowedTabs () {
      const allowed = { preauth: this.canPreauth, cash: this.canCash, reports: this.canReports, settlements: this.canSettlements, quality: this.canSettlements };
      return TABS.filter(t => allowed[t]);
    }
  },
  created () {
    const wanted = this.$route.query.tab;
    this.tab = this.allowedTabs.includes(wanted) ? wanted : (this.allowedTabs[0] || 'preauth');
  },
  watch: { tab (t) { this.$router.replace({ query: { ...this.$route.query, tab: t } }).catch(() => {}); } }
};
</script>
