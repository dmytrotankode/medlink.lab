/**
 * Кеш довідників (/dictionaries/{name}) з TTL. Використовується селектами в усіх формах.
 */
import labApi from '../../services/labApiService';
import { nameMap, nameOf } from '../../utils/displayNames';

const TTL_MS = 5 * 60 * 1000;

const MAX_PAGE_SIZE = 500; // верхня межа API (PagingQuery.SafePageSize)

// Сервер за замовчуванням віддає лише 50 записів; довідники кешуються цілком, тому дочитуємо всі сторінки.
async function loadAllPages (name, params) {
  const first = await labApi.dictList(name, { pageSize: MAX_PAGE_SIZE, ...params });
  if (!first || Array.isArray(first) || !Array.isArray(first.items)) return first;
  const items = [...first.items];
  const total = Number(first.total) || items.length;
  const size = Number(first.pageSize) || MAX_PAGE_SIZE;
  for (let page = (Number(first.page) || 1) + 1; items.length < total && (page - 1) * size < total; page++) {
    const next = await labApi.dictList(name, { pageSize: MAX_PAGE_SIZE, ...params, page });
    if (!next || !Array.isArray(next.items) || !next.items.length) break;
    items.push(...next.items);
  }
  return items;
}

const state = {
  cache: {} // name -> { items, loadedAt }
};

const getters = {
  items: s => name => (s.cache[name] && s.cache[name].items) || [],
  byId: s => (name, id) => ((s.cache[name] && s.cache[name].items) || []).find(x => String(x.id) === String(id)) || null,
  options: s => (name, labelField = 'name', valueField = 'id') =>
    ((s.cache[name] && s.cache[name].items) || []).map(x => ({ value: x[valueField], label: x[labelField], item: x })),
  // Назви показників і профілів за кодом (правило B1: на екрані — назва, не код). Довідник завантажує сторінка: loadMany(['tests', 'profiles']).
  testNames: s => nameMap((s.cache.tests && s.cache.tests.items) || []),
  profileNames: s => nameMap((s.cache.profiles && s.cache.profiles.items) || []),
  testName: (s, g) => code => nameOf(g.testNames, code),
  profileName: (s, g) => code => nameOf(g.profileNames, code)
};

const mutations = {
  SET (s, { name, items }) {
    s.cache = { ...s.cache, [name]: { items: Array.isArray(items) ? items : (items && items.items) || [], loadedAt: Date.now() } };
  },
  INVALIDATE (s, name) {
    const next = { ...s.cache };
    delete next[name];
    s.cache = next;
  },
  RESET (s) { s.cache = {}; }
};

const actions = {
  async load ({ commit, state: s }, payload) {
    const name = typeof payload === 'string' ? payload : payload.name;
    const force = typeof payload === 'object' && payload.force;
    const params = (typeof payload === 'object' && payload.params) || {};
    const cached = s.cache[name];
    if (!force && cached && Date.now() - cached.loadedAt < TTL_MS) return cached.items;
    // Підрозділи лабораторії живуть окремим ресурсом /sections (FR-SEC-002: обов'язкові для показника).
    const items = name === 'sections' ? await labApi.sections() : await loadAllPages(name, params);
    commit('SET', { name, items });
    return s.cache[name].items;
  },
  async loadMany ({ dispatch }, names) {
    const res = await Promise.allSettled(names.map(n => dispatch('load', n)));
    return res;
  },
  invalidate ({ commit }, name) {
    commit('INVALIDATE', name);
  },
  reset ({ commit }) {
    commit('RESET');
  }
};

export default { namespaced: true, state, getters, mutations, actions };
