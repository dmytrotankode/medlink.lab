/**
 * Стан лабораторного модуля: зведення робочого листа, стан коннекторів/аналізаторів,
 * доступність API (для банера «API недоступне»), опитування кожні 30 с.
 */
import labApi from '../../services/labApiService';
import { allows } from '../../utils/resultRules';

const POLL_MS = 30000;
let pollTimer = null;

const state = {
  summary: { pending: 0, needsReview: 0, panic: 0, cito: 0, autoVerifiedToday: 0 },
  connectors: [],
  analyzers: [],
  gateway: null,
  activeLockouts: [],
  apiOffline: false,
  lastError: null,
  lastRefreshAt: null,
  refreshing: false
};

const getters = {
  panicCount: s => Number(s.summary && s.summary.panic) || 0,
  citoCount: s => Number(s.summary && s.summary.cito) || 0,
  needsReviewCount: s => Number(s.summary && s.summary.needsReview) || 0,
  // FR-GW-009: N/M — прилади на зв'язку / активні прилади (сервер: GET /gateway/status); без нього — за коннекторами
  gatewayOnline: s => s.gateway ? s.gateway.analyzersOnline : s.connectors.filter(c => c.status === 'ACTIVE').length,
  gatewayTotal: s => s.gateway ? s.gateway.analyzersActive : s.connectors.filter(c => c.status !== 'DISABLED').length,
  gatewayConnectorsOnline: s => s.gateway ? s.gateway.connectorsOnline : s.connectors.filter(c => c.status === 'ACTIVE').length,
  gatewayConnectorsTotal: s => s.gateway ? s.gateway.connectorsTotal : s.connectors.filter(c => c.status !== 'DISABLED').length,
  analyzersOnline: s => s.analyzers.filter(a => a.isOnline).length,
  lockoutCount: s => s.activeLockouts.length
};

const mutations = {
  SET_SUMMARY (s, v) { s.summary = { ...state.summary, ...(v || {}) }; },
  SET_CONNECTORS (s, v) { s.connectors = Array.isArray(v) ? v : (v && v.items) || []; },
  SET_ANALYZERS (s, v) { s.analyzers = Array.isArray(v) ? v : (v && v.items) || []; },
  SET_GATEWAY (s, v) { s.gateway = v || null; },
  SET_LOCKOUTS (s, v) { s.activeLockouts = Array.isArray(v) ? v : (v && v.items) || []; },
  SET_API_OFFLINE (s, v) { s.apiOffline = !!v; },
  SET_LAST_ERROR (s, v) { s.lastError = v; },
  SET_REFRESHING (s, v) { s.refreshing = v; },
  SET_REFRESHED (s) { s.lastRefreshAt = new Date().toISOString(); },
  RESET (s) {
    s.summary = { pending: 0, needsReview: 0, panic: 0, cito: 0, autoVerifiedToday: 0 };
    s.connectors = [];
    s.analyzers = [];
    s.gateway = null;
    s.activeLockouts = [];
    s.lastRefreshAt = null;
  }
};

const actions = {
  async refreshStatus ({ commit, rootGetters, rootState }) {
    commit('SET_REFRESHING', true);
    const modules = rootGetters['context/modules'];
    const qcOn = !modules || modules.qc !== false;
    // стан шлюзу за приладами — для профілів із правом читання результатів (інакше API відповіло б 403)
    const canGateway = allows(rootState.context && rootState.context.rights, 'ResultsRead');
    const results = await Promise.allSettled([
      labApi.worklistSummary(),
      labApi.getConnectors(),
      labApi.getAnalyzers(),
      qcOn ? labApi.qcLockouts(true) : Promise.reject(new Error('skipped')),
      canGateway ? labApi.gatewayStatus() : Promise.reject(new Error('skipped'))
    ]);
    if (!canGateway) commit('SET_GATEWAY', null);
    if (!qcOn) commit('SET_LOCKOUTS', []);
    if (results[0].status === 'fulfilled') commit('SET_SUMMARY', results[0].value);
    if (results[1].status === 'fulfilled') commit('SET_CONNECTORS', results[1].value);
    if (results[2].status === 'fulfilled') commit('SET_ANALYZERS', results[2].value);
    if (results[3].status === 'fulfilled') commit('SET_LOCKOUTS', results[3].value);
    if (results[4].status === 'fulfilled') commit('SET_GATEWAY', results[4].value);
    commit('SET_REFRESHED');
    commit('SET_REFRESHING', false);
  },

  startPolling ({ dispatch }) {
    if (pollTimer) return;
    dispatch('refreshStatus');
    pollTimer = setInterval(() => dispatch('refreshStatus'), POLL_MS);
  },

  reset ({ commit }) {
    commit('RESET');
  },

  stopPolling () {
    if (pollTimer) {
      clearInterval(pollTimer);
      pollTimer = null;
    }
  }
};

export default { namespaced: true, state, getters, mutations, actions };
