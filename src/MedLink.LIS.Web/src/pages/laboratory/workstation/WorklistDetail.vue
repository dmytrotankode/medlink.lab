<template>
  <div class="worklist-detail medlink-card" data-testid="worklistDetail">
    <div class="medlink-card__title">
      <span><q-icon name="assignment_ind" class="q-mr-xs" />{{ $tr('Деталі дослідження') }}</span>
    </div>
    <empty-state v-if="!row" :title="$tr('Оберіть рядок у черзі')" icon="touch_app" :hint="$tr('Подвійний клік або Enter — введення результату; Esc — скасувати')" />
    <div v-else class="row q-col-gutter-md q-pa-md">
      <!-- Ліва: метадані пацієнта та дослідження -->
      <div class="col-12 col-md-5">
        <div class="text-caption text-grey-7">{{ $tr('Пацієнт') }}</div>
        <div class="text-subtitle1 text-weight-bold">{{ row.patientName || '—' }}</div>
        <div class="text-caption">{{ row.patientAgeGender }}</div>
        <q-list dense class="q-mt-sm">
          <q-item class="q-px-none"><q-item-section><q-item-label caption>{{ $tr('Замовлення') }}</q-item-label><q-item-label><a href="#" class="text-primary" @click.prevent="$emit('open-order', row)">{{ row.orderNumber }}</a> <q-badge v-if="row.isCito" color="deep-orange-6" label="CITO" /></q-item-label></q-item-section></q-item>
          <q-item class="q-px-none"><q-item-section><q-item-label caption>{{ $tr('Проба') }}</q-item-label><q-item-label class="mono">{{ row.barcode }}</q-item-label></q-item-section></q-item>
          <q-item class="q-px-none"><q-item-section><q-item-label data-guide-id="workstation-analyzer" caption>{{ $tr('Аналізатор') }}</q-item-label><q-item-label>{{ row.analyzerName || $tr('ручне введення') }} <q-badge v-if="row.isLockedOut" color="purple-6"><q-icon name="lock" size="10px" /> {{ $tr('Lockout ВКЯ') }}</q-badge></q-item-label></q-item-section></q-item>
          <q-item class="q-px-none"><q-item-section><q-item-label caption>{{ $tr('Введено / верифіковано') }}</q-item-label><q-item-label>{{ row.enteredAt | datetime }} / {{ row.verifiedAt | datetime }}</q-item-label></q-item-section></q-item>
        </q-list>
        <div data-guide-id="workstation-detail-actions" class="section-title q-mt-sm">{{ $tr('Дії процесу') }}</div>
        <order-actions-bar :allowed="actions" :source="actionsSource" :status="orderStatus" dense :only="['ENTER_RESULT', 'VERIFY', 'RERUN', 'REJECT', 'RELEASE', 'REOPEN']" @action="$emit('order-action', { row, action: $event })" />
      </div>
      <!-- Права: результат -->
      <div class="col-12 col-md-7">
        <div class="row items-center justify-between">
          <div>
            <div class="text-caption text-grey-7">{{ $tr('Показник') }}</div>
            <div class="text-subtitle1 text-weight-bold">{{ row.testName || row.testCode }}<q-tooltip v-if="row.testName">{{ row.testCode }}</q-tooltip></div>
          </div>
          <status-chip :value="row.status" type="test" icon />
        </div>
        <div class="row items-end q-col-gutter-md q-mt-xs">
          <div class="col-5">
            <div class="text-caption text-grey-7">{{ $tr('Результат') }}</div>
            <div class="text-h4" :class="valueClass">{{ displayValue }} <span class="text-subtitle2 text-grey-7">{{ row.unit | unit }}</span></div>
            <flag-marker :flag="row.flag || 'NONE'" show-label />
          </div>
          <div class="col-7">
            <div class="text-caption text-grey-7">{{ $tr('Референтний інтервал') }}</div>
            <div class="text-weight-bold">{{ referenceDisplay(row) || '—' }}</div>
            <div class="text-caption text-grey-7">{{ $tr('крит.: {0} / {1}', [_f('num')(row.critLow), _f('num')(row.critHigh)]) }}</div>
            <div v-if="row.previousValue !== undefined && row.previousValue !== null" class="text-caption q-mt-xs">
              {{ $tr('Попереднє:') }} <b>{{ row.previousValue | num }}</b> ({{ row.previousAt | datetime }}) ·
              Δ <span :class="row.deltaAlert ? 'text-orange-9 text-weight-bold' : ''">{{ row.deltaPercent | pct }}</span>
            </div>
          </div>
        </div>
        <q-banner v-if="row.isLockedOut" dense rounded class="bg-purple-1 text-purple-9 q-mt-sm"><q-icon name="lock" /> {{ $tr('Заблоковано контролем якості') }}</q-banner>
        <q-banner v-if="row.deltaAlert" dense rounded class="bg-orange-1 text-orange-9 q-mt-sm"><q-icon name="trending_up" /> {{ $tr('Різке відхилення від попереднього результату') }}</q-banner>
        <div v-if="row.operatorComment || row.verificationComment" class="q-mt-sm text-caption">
          <div v-if="row.operatorComment"><b>{{ $tr('Оператор:') }}</b> {{ row.operatorComment }}</div>
          <div v-if="row.verificationComment"><b>{{ $tr('Лікар:') }}</b> {{ row.verificationComment }}</div>
        </div>
        <div class="row q-gutter-sm q-mt-md">
          <span class="inline-block">
            <q-btn color="primary" icon="edit_note" :label="$tr('Ввести / змінити')" no-caps data-testid="detailEdit" :disable="!!enterReason" @click="$emit('edit', row)" />
            <q-tooltip v-if="enterReason">{{ enterReason }}</q-tooltip>
          </span>
          <span class="inline-block">
            <q-btn data-guide-id="workstation-detail-verify" outline color="green-8" icon="how_to_reg" :label="$tr('Верифікувати')" no-caps data-testid="detailVerify" :disable="!!verifyReason" @click="$emit('verify', row)" />
            <q-tooltip v-if="verifyReason">{{ verifyReason }}</q-tooltip>
          </span>
          <span class="inline-block">
            <q-btn outline color="teal-7" icon="verified" :label="$tr('Автоверифікація')" no-caps data-testid="detailAutoverify" :disable="!!autoReason" @click="$emit('autoverify', row)" />
            <q-tooltip v-if="autoReason">{{ autoReason }}</q-tooltip>
          </span>
          <q-btn v-if="noticeAllowed" flat color="negative" icon="campaign" :label="$tr('Сповіщення')" no-caps data-guide-id="workstation-detail-critical-notice" data-testid="detailCriticalNotice" @click="noticeOpen = true"><q-tooltip>{{ $tr('Записати сповіщення про критичне значення') }}</q-tooltip></q-btn>
          <q-btn v-if="changeAnalyzerAllowed" flat color="purple-6" icon="swap_horiz" :label="$tr('Змінити прилад')" no-caps data-guide-id="workstation-detail-change-analyzer" data-testid="detailChangeAnalyzer" @click="analyzerOpen = true" />
          <q-btn data-guide-id="workstation-detail-history" flat color="grey-8" icon="history" :label="$tr('Історія')" no-caps @click="$emit('history', row)" />
          <q-btn v-if="canInterpret && row.status !== 'REJECTED' && row.value !== null && row.value !== undefined" flat color="deep-purple-6" icon="flag" :label="$tr('Прапорець')" no-caps data-guide-id="workstation-detail-flag" data-testid="detailFlag" @click="$emit('flag', row)" />
          <q-btn v-if="canInterpret" flat color="deep-purple-6" icon="rate_review" :label="$tr('Інтерпретація')" no-caps data-guide-id="workstation-detail-interpretation" data-testid="detailInterpretation" @click="$emit('interpret', row)" />
          <q-btn v-if="canAnnul && ['VERIFIED', 'AUTO_VERIFIED'].includes(row.status)" flat color="negative" icon="block" :label="$tr('Анулювати')" no-caps data-guide-id="workstation-detail-annul" data-testid="detailAnnul" @click="$emit('annul', row)" />
        </div>
      </div>
    </div>
    <critical-notice-dialog v-model="noticeOpen" :result="row" @saved="$emit('refresh')" />
    <change-analyzer-dialog v-model="analyzerOpen" :row="row" @done="$emit('refresh')" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import OrderActionsBar from '../../../components/orders/OrderActionsBar.vue';
import CriticalNoticeDialog from '../../../components/critical/CriticalNoticeDialog.vue';
import ChangeAnalyzerDialog from '../../../components/analyzers/ChangeAnalyzerDialog.vue';
import { canRecordCriticalNotice, canChangeAnalyzerInWork } from '../../../utils/criticalNotice';
import { flagMeta } from '../../../utils/statuses';
import { referenceDisplay, formatNumber } from '../../../utils/format';
import { resolveActions, allowedActionsOf } from '../../../utils/orderActions';
import { enterBlockReason, verifyBlockReason, rightBlockReason, resultRulesContext, allows, AUTOVERIFY_OPERATION } from '../../../utils/resultRules';

export default {
  name: 'WorklistDetail',
  components: { OrderActionsBar, CriticalNoticeDialog, ChangeAnalyzerDialog },
  data () { return { noticeOpen: false, analyzerOpen: false }; },
  props: {
    row: { type: Object, default: null },
    order: { type: Object, default: null }
  },
  computed: {
    rules () { return resultRulesContext(this.$store); },
    enterReason () { return this.row ? enterBlockReason(this.row, this.rules.rights) : ''; },
    canInterpret () { return allows(this.rules.rights, 'ResultInterpretationWrite'); },
    noticeAllowed () { return canRecordCriticalNotice(this.row, this.rules.rights); },
    changeAnalyzerAllowed () { return canChangeAnalyzerInWork(this.row, this.rules.rights); },
    canAnnul () { return allows(this.rules.rights, 'ResultAnnul'); },
    verifyReason () {
      if (!this.row) return '';
      const byRight = verifyBlockReason(this.rules.rights, this.rules.roles, this.rules.clinic);
      if (byRight) return byRight;
      return ['RESULTED', 'NEEDS_REVIEW'].includes(this.row.status) ? '' : _tr('Верифікувати можна показник зі статусом «Є результат» або «Очікує лікаря»');
    },
    autoReason () {
      if (!this.row) return '';
      const byRight = rightBlockReason(this.rules.rights, AUTOVERIFY_OPERATION);
      if (byRight) return byRight;
      return this.row.status === 'RESULTED' ? '' : _tr('Автоверифікація доступна для показника зі статусом «Є результат»');
    },
    displayValue () {
      const v = this.row && this.row.value;
      if (v === null || v === undefined || v === '') return '—';
      return isNaN(Number(v)) ? v : formatNumber(v);
    },
    valueClass () { return this.row && this.row.value !== null && this.row.value !== undefined ? flagMeta(this.row.flag || 'NONE').css : 'val-empty'; },
    orderStatus () { return (this.order && this.order.status) || (this.row && this.row.orderStatus) || ''; },
    resolved () {
      if (this.row && Array.isArray(this.row.allowedActions)) return { actions: allowedActionsOf(this.row), source: 'api' };
      return resolveActions(this.order || { status: this.orderStatus || 'IN_PROGRESS' }, null);
    },
    actions () { return this.resolved.actions; },
    actionsSource () { return this.resolved.source; }
  },
  methods: {
    referenceDisplay,
    shortId (id) { return id ? String(id).slice(0, 8) : ''; }
  }
};
</script>
