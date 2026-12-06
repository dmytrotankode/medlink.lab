<template>
  <div class="verification-page bench-page" data-testid="verificationPage">
    <div class="bench-ph">
      <h1 class="bench-title">{{ $tr('Верифікація') }}</h1>
      <q-input ref="search" v-model="search" dense outlined clearable debounce="400" class="bench-search" :placeholder="$tr('Пацієнт, №, штрихкод, послуга')" data-testid="verSearch">
        <template v-slot:prepend><q-icon name="search" /></template>
      </q-input>
      <q-select v-model="sectionId" dense outlined clearable emit-value map-options :options="sectionOptions" :label="$tr('Підрозділ')" style="min-width: 170px" data-testid="verSection" />
      <q-toggle v-model="cito" label="CITO" color="deep-orange-6" keep-color dense />
      <q-space />
      <q-tabs v-model="state" dense no-caps inline-label active-color="primary" indicator-color="primary" class="text-grey-8" data-testid="verTabs">
        <q-tab name="todo" :label="$tr('Очікують')" />
        <q-tab name="critical" :label="$tr('Критичні')" />
        <q-tab name="done" :label="$tr('Верифіковані')" />
      </q-tabs>
      <q-btn-toggle
        :value="prefs.mode === 'tests' ? 'md' : prefs.mode"
        dense no-caps unelevated
        toggle-color="primary" color="white" text-color="grey-9" class="bench-seg"
        :options="[{ value: 'tests', label: $tr('За показником') }, { value: 'md', label: $tr('За направленнями') }]"
        data-testid="verMode"
        @input="setMode"
      />
    </div>
    <div class="bench-body">
      <bench-workspace
        ref="bench"
        role="doctor"
        :query="query"
        :prefs="prefs"
        :filtered="!!(search || sectionId || cito)"
        :verify-block="verifyBlock"
        @update-prefs="updatePrefs"
        @open-order="openOrder"
        @search="focusSearch"
        @reset-filters="resetFilters"
      />
    </div>
  </div>
</template>

<script>
import BenchWorkspace from '../../../components/bench/BenchWorkspace.vue';
import { loadPrefs, normalizePrefs, debouncedSaver } from '../../../utils/benchPrefs';
import { verifyBlockReason, resultRulesContext } from '../../../utils/resultRules';

/** Екран «Верифікація» (рішення 4, WS3): той самий master-detail, що й робочий стіл; лікар переглядає направлення цілком */
export default {
  name: 'VerificationPage',
  components: { BenchWorkspace },
  data () {
    return {
      prefs: normalizePrefs(null, 'verify'),
      search: '', sectionId: null, cito: false, state: 'todo',
      sections: [], saver: null
    };
  },
  computed: {
    rules () { return resultRulesContext(this.$store); },
    verifyBlock () { return verifyBlockReason(this.rules.rights, this.rules.roles, this.rules.clinic); },
    sectionOptions () { return this.sections.map(s => ({ value: s.id, label: s.name })); },
    query () { return { search: this.search || null, labSectionId: this.sectionId, cito: this.cito ? true : null, state: this.state }; }
  },
  async created () {
    this.saver = debouncedSaver(this.$api, 'verify');
    this.$store.dispatch('dictionaries/load', 'tests');
    this.$api.sections().then(r => { this.sections = Array.isArray(r) ? r : (r && r.items) || []; }).catch(() => {});
    if (this.$route.query.state) this.state = String(this.$route.query.state);
    this.prefs = await loadPrefs(this.$api, 'verify');
  },
  methods: {
    setMode (m) {
      // «За показником» — плаский список робочого столу з показниками, що чекають лікаря
      if (m === 'tests') { this.$router.push({ name: 'lab-workstation', query: { view: 'tests', status: 'RESULTED,NEEDS_REVIEW' } }).catch(() => {}); return; }
      this.updatePrefs({ mode: m });
    },
    updatePrefs (patch) {
      this.prefs = normalizePrefs({ ...this.prefs, ...patch }, 'verify');
      this.saver(this.prefs);
    },
    openOrder (r) { if (r && r.orderId) this.$router.push({ name: 'lab-order-card', params: { id: r.orderId } }).catch(() => {}); },
    focusSearch () { if (this.$refs.search) this.$refs.search.focus(); },
    resetFilters () { this.search = ''; this.sectionId = null; this.cito = false; }
  }
};
</script>

<style>
.bench-page { display: flex; flex-direction: column; height: calc(100vh - 110px); min-height: 480px; gap: 8px; }
.bench-ph { display: flex; align-items: center; gap: 8px; min-height: 36px; flex-wrap: wrap; }
.bench-title { font-size: 17px; line-height: 1.2; margin: 0 10px 0 0; font-weight: 600; white-space: nowrap; }
.bench-search { width: 250px; }
.bench-seg { border: 1px solid #c5d3e6; }
.bench-body { flex: 1; min-height: 0; }
</style>
