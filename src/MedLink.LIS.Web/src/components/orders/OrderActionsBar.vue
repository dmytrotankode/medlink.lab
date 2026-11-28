<template>
  <div class="order-actions-bar row items-center q-gutter-xs" data-testid="orderActions">
    <div v-if="!visibleCodes.length" class="text-caption text-grey-7" data-testid="noActions">{{ $tr('На цьому етапі для вашої ролі немає доступних дій.') }}</div>
    <template v-for="code in barCodes">
      <q-btn
        :key="code"
        :color="meta(code).color"
        :icon="meta(code).icon"
        :label="dense ? undefined : meta(code).label"
        :disable="!isAllowed(code) || busy"
        :outline="!isAllowed(code)"
        :round="dense"
        :flat="dense"
        unelevated
        no-caps
        :size="dense ? 'sm' : 'md'"
        :data-testid="`action-${code}`"
        :data-allowed="isAllowed(code) ? '1' : '0'"
        @click="$emit('action', code)"
      >
        <q-tooltip>
          <b>{{ meta(code).label }}</b><br>
          <span v-if="isAllowed(code)">{{ meta(code).hint }}</span>
          <span v-else>{{ $tr('Недоступно для статусу «{0}»', [statusLabel]) }}</span>
        </q-tooltip>
      </q-btn>
    </template>
    <q-btn data-guide-id="order-action-done"
      v-if="simplifiedDone && isAllowed('VERIFY')"
      color="green-8" icon="task_alt" :label="$tr('Виконано')" :disable="busy" unelevated no-caps
      data-testid="action-DONE" data-allowed="1"
      @click="$emit('action', 'VERIFY')"
    >
      <q-tooltip><b>{{ $tr('Виконано') }}</b><br><span>{{ $tr('Показники готові: результат одразу бачить лікар') }}</span></q-tooltip>
    </q-btn>
    <q-btn-dropdown data-guide-id="order-actions-more" v-if="moreCodes.length" flat dense no-caps color="grey-8" :label="$tr('Ще')" data-testid="orderActionsMore">
      <q-list dense>
        <q-item v-for="code in moreCodes" :key="code" v-close-popup clickable :disable="busy" :data-testid="`action-${code}`" @click="$emit('action', code)">
          <q-item-section avatar><q-icon :name="meta(code).icon" :color="meta(code).color" /></q-item-section>
          <q-item-section>{{ meta(code).label }}</q-item-section>
        </q-item>
      </q-list>
    </q-btn-dropdown>
    <q-badge v-if="source === 'local'" outline color="grey-6" class="q-ml-sm" :title="$tr('API не повернуло allowedActions — використано локальні правила за статусом')">{{ $tr('правила: локальні') }}</q-badge>
  </div>
</template>

<script>
import { mapState } from 'vuex';
import { ORDER_ACTIONS, ACTION_ORDER } from '../../utils/orderActions';
import { ORDER_STATUS } from '../../utils/statuses';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'OrderActionsBar',
  props: {
    allowed: { type: Array, default: () => [] },
    source: { type: String, default: 'api' },
    status: { type: String, default: '' },
    busy: { type: Boolean, default: false },
    dense: { type: Boolean, default: false },
    only: { type: Array, default: null }
  },
  computed: {
    ...mapState('context', ['rights', 'clinic']),
    simplifiedDone () { return !!(this.clinic && this.clinic.simplifiedProcess) && !this.dense && !this.only; },
    barCodes () { return this.simplifiedDone ? this.visibleCodes.filter(c => ['COLLECT', 'RECEIVE', 'ENTER_RESULT'].includes(c)) : this.visibleCodes; },
    moreCodes () { return this.simplifiedDone ? this.visibleCodes.filter(c => !this.barCodes.includes(c) && this.isAllowed(c)) : []; },
    visibleCodes () {
      const codes = this.only || ACTION_ORDER;
      return codes.filter(c => ORDER_ACTIONS[c] && this.accessLevel(c) > 0);
    },
    statusLabel () { return (ORDER_STATUS[this.status] || {}).label || this.status; }
  },
  methods: {
    meta (code) { return ORDER_ACTIONS[code]; },
    accessLevel (code) { return getOperationAccessLevel(this.rights, ORDER_ACTIONS[code].operation); },
    isAllowed (code) { return this.accessLevel(code) === 2 && this.allowed.includes(code); }
  }
};
</script>
