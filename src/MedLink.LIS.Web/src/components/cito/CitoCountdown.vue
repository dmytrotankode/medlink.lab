<template>
  <!-- CITO КДЛ наживо (FR-REG-004): зворотний відлік до строку видачі, оновлюється щохвилини -->
  <q-badge :color="badge.color" :label="badge.label" :class="{ 'cito-overdue': badge.overdue }" data-testid="citoCountdown">
    <q-tooltip v-if="dueAt">{{ $tr('Строк видачі CITO: {0}', [dueText]) }}</q-tooltip>
  </q-badge>
</template>

<script>
import { citoBadge } from '../../utils/citoSla';

export default {
  name: 'CitoCountdown',
  props: {
    dueAt: { type: String, default: null },
    overdue: { type: Boolean, default: false }
  },
  data () { return { now: Date.now(), timer: null }; },
  computed: {
    badge () { return citoBadge(this.dueAt, this.now, this.overdue); },
    dueText () { return this.dueAt ? new Date(this.dueAt).toLocaleString('uk-UA', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : ''; }
  },
  mounted () { this.timer = setInterval(() => { this.now = Date.now(); }, 30000); },
  beforeDestroy () { clearInterval(this.timer); }
};
</script>

<style lang="stylus" scoped>
.cito-overdue
  font-weight 700
</style>
