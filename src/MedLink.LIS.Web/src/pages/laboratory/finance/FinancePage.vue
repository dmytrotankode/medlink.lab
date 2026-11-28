<template>
  <div data-guide-id="finance-page" class="finance-page" data-testid="financePage">
    <page-header :title="$tr('Фінанси і взаєморозрахунки')" icon="fas fa-coins" :subtitle="$tr('Погодження страхової, каса і РРО, фінансові звіти, рахунки зовнішніх лабораторій')" :breadcrumbs="[{ label: $tr('Фінанси') }]" />

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary">
      <q-tab data-guide-id="finance-tab-preauth" v-if="canPreauth" name="preauth" icon="verified" :label="$tr('Погодження страхової')" data-testid="tab-preauth" />
      <q-tab data-guide-id="finance-tab-cash" v-if="canCash" name="cash" icon="point_of_sale" :label="$tr('Каса і зміни')" data-testid="tab-cash" />
      <q-tab data-guide-id="finance-tab-reports" v-if="canReports" name="reports" icon="assessment" :label="$tr('Фінансові звіти')" data-testid="tab-reports" />
      <q-tab data-guide-id="finance-tab-settlements" v-if="canSettlements" name="settlements" icon="receipt_long" :label="$tr('Рахунки лабораторій')" data-testid="tab-settlements" />
      <q-tab data-guide-id="finance-tab-quality" v-if="canSettlements" name="quality" icon="rule" :label="$tr('Якість партнерів')" data-testid="tab-quality" />
      <q-tab data-guide-id="finance-tab-partners" v-if="canSettlements" name="partners" icon="swap_horiz" :label="$tr('Взаєморозрахунки з партнерами')" data-testid="tab-partners" />
      <q-tab data-guide-id="finance-tab-discounts" v-if="canDiscounts" name="discounts" icon="local_offer" :label="$tr('Знижки й промокоди')" data-testid="tab-discounts" />
    </q-tabs>

    <div class="q-mt-sm">
      <preauth-tab v-if="canPreauth" v-show="tab === 'preauth'" />
      <cash-tab v-if="canCash" v-show="tab === 'cash'" />
      <reports-tab v-if="canReports" v-show="tab === 'reports'" />
      <settlements-tab v-if="canSettlements" v-show="tab === 'settlements'" />
      <partner-quality-tab v-if="canSettlements" v-show="tab === 'quality'" />
      <partner-settlements-tab v-if="canSettlements" v-show="tab === 'partners'" />
      <discounts-tab v-if="canDiscounts" v-show="tab === 'discounts'" />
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
import PartnerSettlementsTab from './PartnerSettlementsTab.vue';
import DiscountsTab from './DiscountsTab.vue';

const TABS = ['preauth', 'cash', 'reports', 'settlements', 'quality', 'partners', 'discounts'];

export default {
  name: 'FinancePage',
  components: { PreauthTab, CashTab, ReportsTab, SettlementsTab, PartnerQualityTab, PartnerSettlementsTab, DiscountsTab },
  data () { return { tab: 'preauth' }; },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canPreauth () { return getOperationAccessLevel(this.rights, 'PreauthRead') > 0; },
    canCash () { return getOperationAccessLevel(this.rights, 'CashRead') > 0; },
    canReports () { return getOperationAccessLevel(this.rights, 'FinanceReportsRead') > 0; },
    canSettlements () { return getOperationAccessLevel(this.rights, 'PerformerSettlementsRead') > 0; },
    canDiscounts () { return getOperationAccessLevel(this.rights, 'DiscountManage') > 0; },
    allowedTabs () {
      const allowed = { preauth: this.canPreauth, cash: this.canCash, reports: this.canReports, settlements: this.canSettlements, quality: this.canSettlements, partners: this.canSettlements, discounts: this.canDiscounts };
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
