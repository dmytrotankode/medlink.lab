<template>
  <div class="brd" data-testid="benchRowDetails">
    <div v-if="row.resultSource === 'CORRECTED'" class="brd-corr" data-testid="benchCorrection">
      <q-icon name="edit" size="16px" />
      <span>{{ $tr('Виміряно приладом') }} <b>{{ dec(row.instrumentValue) }}</b><template v-if="row.analyzerName"> ({{ row.analyzerName }})</template></span>
      <q-icon name="arrow_forward" size="14px" />
      <span>{{ $tr('Виправлено') }} <b>{{ dec(row.value) }}</b> {{ row.unit | unit }}</span>
      <span v-if="lastCorrection" class="text-grey-8">· {{ $tr('Причина') }}: {{ lastCorrection.reasonName || '' }}<template v-if="lastCorrection.reasonText"> — {{ lastCorrection.reasonText }}</template> · {{ lastCorrection.actorName }}</span>
    </div>
    <div v-if="row.warnings && row.warnings.length" class="brd-warn">
      <div v-for="(w, i) in row.warnings" :key="i"><q-icon name="info" size="14px" class="q-mr-xs" />{{ w }}</div>
    </div>
    <div v-if="row.operatorComment" class="text-caption q-mb-xs">{{ $tr('Коментар') }}: {{ row.operatorComment }}</div>
    <q-linear-progress v-if="loading" indeterminate size="2px" />
    <result-history-table :items="history" />
  </div>
</template>

<script>
import ResultHistoryTable from '../results/ResultHistoryTable.vue';

/** Розгорнутий рядок показника (рішення 4.4): значення приладу й причина виправлення, попередження, історія версій (W0A) */
export default {
  name: 'ResultRowDetails',
  components: { ResultHistoryTable },
  props: { row: { type: Object, required: true } },
  data () { return { history: [], loading: false }; },
  computed: {
    lastCorrection () {
      const list = this.history.filter(h => h.source === 'CORRECTION' || h.reasonCode);
      return list.length ? list[0] : null;
    }
  },
  watch: { 'row.resultId' () { this.load(); }, 'row.value' () { this.load(); } },
  mounted () { this.load(); },
  methods: {
    dec (v) { return v === null || v === undefined ? '—' : String(v).replace('.', ','); },
    async load () {
      if (!this.row || !this.row.orderTestId) return;
      this.loading = true;
      try {
        const r = await this.$api.resultHistory(this.row.orderTestId);
        const list = Array.isArray(r) ? r : (r && r.items) || [];
        this.history = list.slice().sort((a, b) => new Date(b.at || 0) - new Date(a.at || 0));
      } catch (e) { this.history = []; } finally { this.loading = false; }
    }
  }
};
</script>

<style>
.brd { padding: 6px 12px 10px 44px; background: #fbfcfe; border-bottom: 1px solid #e3e8ef; }
.brd-corr { display: flex; align-items: center; gap: 8px; color: #a86400; background: #fff4e0; border: 1px solid #f3d9a8; border-radius: 4px; padding: 4px 8px; margin-bottom: 6px; font-size: 12.5px; }
.brd-warn { color: #6b4e00; font-size: 12px; margin-bottom: 6px; }
</style>
