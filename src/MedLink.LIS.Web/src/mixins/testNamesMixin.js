/**
 * Назва показника за кодом для екранів, де API віддає лише код (правило B1: на екрані — назва, не код).
 * Довідник показників кешується в store (dictionaries, TTL 5 хв), тож повторне підключення не робить зайвих запитів.
 */
export default {
  created () { this.$store.dispatch('dictionaries/load', 'tests').catch(() => {}); },
  methods: {
    testTitle (codeOrRow) {
      if (codeOrRow && typeof codeOrRow === 'object') return codeOrRow.testName || this.$store.getters['dictionaries/testName'](codeOrRow.testCode);
      return this.$store.getters['dictionaries/testName'](codeOrRow);
    }
  }
};
