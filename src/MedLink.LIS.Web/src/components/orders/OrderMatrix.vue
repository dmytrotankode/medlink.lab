<template>
  <div class="order-matrix" data-testid="orderMatrix">
    <div class="row items-center q-col-gutter-sm q-mb-sm">
      <div class="col-12 col-md-5">
        <q-input v-model="search" dense outlined clearable :placeholder="$tr('Пошук: код, назва, біоматеріал…')" data-testid="matrixSearch"><template v-slot:prepend><q-icon name="search" /></template></q-input>
      </div>
      <div class="col-12 col-md-7 row items-center q-gutter-xs">
        <span class="text-caption text-grey-7"><q-icon name="star" color="amber-7" /> {{ $tr('Обране:') }}</span>
        <q-chip v-for="f in favoriteRows" :key="'fav' + f.key" dense clickable removable color="amber-1" text-color="grey-9" :icon="isSelected(f) ? 'check_box' : 'check_box_outline_blank'" @click="toggle(f)" @remove="toggleFavorite(f)">{{ f.name }}<q-tooltip>{{ f.code }}</q-tooltip></q-chip>
        <span v-if="!favoriteRows.length" class="text-caption text-grey-5">{{ $tr('немає — натисніть ☆ біля рядка') }}</span>
        <q-btn data-guide-id="ordermatrix-mx-clear" dense flat size="sm" color="grey-7" icon="clear_all" :label="$tr('Очистити вибір')" :disable="!selectedKeys.length" @click="clear" />
      </div>
    </div>

    <api-error-banner v-if="error" :message="error" @retry="load" />
    <div v-if="loading" class="text-center q-pa-md"><q-spinner color="primary" /></div>

    <div v-else class="matrix-scroll medlink-card" :style="{ maxHeight: height }">
      <q-markup-table dense flat class="matrix-table">
        <thead>
          <tr><th style="width: 36px" /><th style="width: 30px" /><th class="text-left">{{ $tr('Назва') }}</th><th class="text-left">{{ $tr('Біоматеріал') }}</th><th class="text-center">{{ $tr('Пробірка') }}</th><th class="text-right">{{ $tr('Ціна') }}</th><th class="text-center">TAT</th></tr>
        </thead>
        <tbody>
          <template v-for="section in groupedRows">
            <tr :key="'s' + section.name" class="matrix-section cursor-pointer" @click="toggleSection(section.name)"><td colspan="7"><q-icon :name="isOpen(section.name) ? 'expand_more' : 'chevron_right'" size="16px" class="q-mr-xs" />{{ section.name }} <span class="text-grey-6">({{ section.count }})</span></td></tr>
            <template v-for="cat in (isOpen(section.name) ? section.categories : [])">
              <tr v-if="cat.name" :key="'c' + section.name + cat.name" class="matrix-category"><td colspan="7">{{ categoryLabel(cat.name) }}</td></tr>
              <tr data-guide-id="ordermatrix-mx-row" v-for="row in cat.rows" :key="row.key" :class="{ 'matrix-row--selected': isSelected(row), 'matrix-row--profile': row.kind === 'PROFILE' }" class="cursor-pointer" :data-testid="`matrix-${row.code}`" @click="toggle(row)">
                <td @click.stop><q-checkbox :value="isSelected(row)" dense @input="toggle(row)" /></td>
                <td @click.stop><q-icon data-testid="mxFavorite" :name="isFavorite(row) ? 'star' : 'star_border'" :color="isFavorite(row) ? 'amber-7' : 'grey-4'" size="18px" class="cursor-pointer" @click="toggleFavorite(row)" /></td>
                <td><div>{{ row.name }}<q-badge v-if="row.kind === 'PROFILE'" color="primary" :label="$tr('профіль')" class="q-ml-xs" /><q-tooltip>{{ row.code }}</q-tooltip></div><div v-if="row.kind === 'PROFILE'" class="text-caption text-grey-6">{{ (row.memberTestCodes || []).map(testName).join(', ') }}</div></td>
                <td class="text-caption">{{ row.biomaterialName || '—' }}</td>
                <td class="text-center"><div v-if="row.tubeColor" :style="{ background: row.tubeColor, width: '14px', height: '22px', borderRadius: '3px 3px 7px 7px', border: '1px solid #999', margin: '0 auto' }" :title="row.tubeName" /><span v-else class="text-grey-5">—</span></td>
                <td class="text-right">{{ row.price | money }}</td>
                <td class="text-center text-caption">{{ row.turnaroundHours ? row.turnaroundHours + (' ' + $tr('год')) : '—' }}</td>
              </tr>
            </template>
          </template>
          <tr v-if="!groupedRows.length"><td colspan="7" class="text-center text-grey-6 q-pa-md">{{ $tr('Нічого не знайдено') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>

    <!-- Підсумок -->
    <div class="row q-col-gutter-md q-mt-sm">
      <div class="col-12 col-md-7">
        <div class="medlink-card">
          <div class="medlink-card__title"><span><q-icon name="science" class="q-mr-xs" />{{ $tr('План пробірок') }}</span><span class="text-caption text-grey-6">{{ $tr('{0} пробірк.', [tubePlan.length]) }}</span></div>
          <q-list v-if="tubePlan.length" dense separator>
            <q-item v-for="t in tubePlan" :key="t.key">
              <q-item-section avatar><div :style="{ background: t.color, width: '18px', height: '28px', borderRadius: '3px 3px 8px 8px', border: '1px solid #999' }" /></q-item-section>
              <q-item-section><q-item-label>{{ t.tubeName }} <span class="text-grey-7">· {{ t.biomaterialName }}</span></q-item-label><q-item-label caption>{{ t.tests.map(testName).join(', ') }}</q-item-label></q-item-section>
              <q-item-section side><q-badge color="grey-7" :label="$tr('{0} тест.', [t.tests.length])" /></q-item-section>
            </q-item>
          </q-list>
          <div v-else class="q-pa-md text-caption text-grey-6">{{ $tr('Оберіть показники — пробірки згрупуються автоматично.') }}</div>
        </div>
      </div>
      <div class="col-12 col-md-5">
        <div class="medlink-card q-pa-md" data-testid="matrixSummary">
          <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Обрано рядків') }}</span><b data-testid="matrixCount">{{ selectedKeys.length }}</b></div>
          <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Показників усього') }}</span><b>{{ allTestCodes.length }}</b></div>
          <q-separator class="q-my-sm" />
          <div class="row items-center justify-between text-h6"><span>{{ $tr('До сплати') }}</span><span class="text-primary" data-testid="matrixTotal">{{ totalPrice | money }}</span></div>
          <slot name="actions" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
/**
 * Матриця призначень: GET /dictionaries/order-matrix → рядки { kind: PROFILE|TEST, id, code, name, section, category,
 * biomaterialName, tubeName, tubeColor, price, turnaroundHours, memberTestIds[], memberTestCodes[] }.
 * Fallback (404): будується з довідників profiles/tests/biomaterials/tube-types.
 */
import { LAB_SECTIONS, categoryLabel } from '../../utils/statuses';
import { nameOf } from '../../utils/displayNames';

export default {
  name: 'OrderMatrix',
  props: {
    value: { type: Object, default: () => ({ profileIds: [], testIds: [] }) },
    height: { type: String, default: '46vh' }
  },
  data () { return { rows: [], loading: false, error: '', search: '', selectedKeys: [], favorites: [], openSections: [] }; },
  computed: {
    employeeId () { return this.$store.state.context.employeeId; },
    // код → назва: рядки-показники матриці + складові профілів (memberTestNames з API) + довідник показників
    testNames () {
      const m = { ...this.$store.getters['dictionaries/testNames'] };
      this.rows.forEach(r => {
        if (r.kind === 'TEST' && r.name) m[r.code] = r.name;
        (r.memberTestCodes || []).forEach((c, i) => { const n = (r.memberTestNames || [])[i]; if (n && !m[c]) m[c] = n; });
      });
      return m;
    },
    filteredRows () {
      const s = (this.search || '').toLowerCase();
      return this.rows.filter(r => !s || `${r.code} ${r.name} ${r.biomaterialName || ''} ${(r.memberTestCodes || []).join(' ')} ${(r.synonyms || []).join(' ')}`.toLowerCase().includes(s));
    },
    groupedRows () {
      const bySection = {};
      this.filteredRows.forEach(r => {
        const sec = r.section || _tr('Інше');
        bySection[sec] = bySection[sec] || {};
        const cat = r.category || '';
        bySection[sec][cat] = bySection[sec][cat] || [];
        bySection[sec][cat].push(r);
      });
      const order = s => { const i = LAB_SECTIONS.indexOf(s); return i < 0 ? 99 : i; };
      return Object.keys(bySection).sort((a, b) => order(a) - order(b) || a.localeCompare(b)).map(name => ({
        name,
        count: Object.values(bySection[name]).reduce((n, arr) => n + arr.length, 0),
        categories: Object.keys(bySection[name]).sort().map(cat => ({ name: cat, rows: bySection[name][cat].sort((a, b) => (a.kind === b.kind ? a.code.localeCompare(b.code) : (a.kind === 'PROFILE' ? -1 : 1))) }))
      }));
    },
    selectedSet () { return new Set(this.selectedKeys); },
    favoriteSet () { return new Set(this.favorites); },
    selectedRows () { return this.rows.filter(r => this.selectedSet.has(r.key)); },
    favoriteRows () { return this.rows.filter(r => this.favorites.includes(r.key)); },
    allTestCodes () {
      const codes = new Set();
      this.selectedRows.forEach(r => { if (r.kind === 'PROFILE') (r.memberTestCodes || []).forEach(c => codes.add(c)); else codes.add(r.code); });
      return [...codes];
    },
    totalPrice () {
      const inProfiles = new Set();
      this.selectedRows.filter(r => r.kind === 'PROFILE').forEach(r => (r.memberTestCodes || []).forEach(c => inProfiles.add(c)));
      return this.selectedRows.reduce((s, r) => s + ((r.kind === 'TEST' && inProfiles.has(r.code)) ? 0 : (Number(r.price) || 0)), 0);
    },
    tubePlan () {
      const groups = {};
      const testRows = this.rows.filter(r => r.kind === 'TEST');
      this.allTestCodes.forEach(code => {
        const t = testRows.find(r => r.code === code);
        if (!t) return;
        const key = `${t.biomaterialName || 'x'}|${t.tubeName || 'def'}`;
        if (!groups[key]) groups[key] = { key, biomaterialName: t.biomaterialName || _tr('Біоматеріал'), tubeName: t.tubeName || _tr('Пробірка за замовчуванням'), color: t.tubeColor || '#bbb', order: t.orderOfDrawIndex || 99, tests: [] };
        groups[key].tests.push(code);
      });
      return Object.values(groups).sort((a, b) => a.order - b.order);
    }
  },
  watch: {
    selectedKeys () { this.emitSelection(); },
    employeeId () { this.loadFavorites(); }
  },
  created () { this.load(); },
  methods: {
    testName (code) { return nameOf(this.testNames, code); },
    categoryLabel,
    isOpen (name) { return this.rows.length <= 300 || !!(this.search && this.search.trim()) || this.openSections.includes(name); },
    toggleSection (name) { this.openSections = this.openSections.includes(name) ? this.openSections.filter(n => n !== name) : [...this.openSections, name]; },
    isSelected (r) { return this.selectedSet.has(r.key); },
    isFavorite (r) { return this.favoriteSet.has(r.key); },
    toggle (r) { this.selectedKeys = this.isSelected(r) ? this.selectedKeys.filter(k => k !== r.key) : [...this.selectedKeys, r.key]; },
    clear () { this.selectedKeys = []; },
    emitSelection () {
      this.$emit('input', {
        profileIds: this.selectedRows.filter(r => r.kind === 'PROFILE').map(r => r.id),
        testIds: this.selectedRows.filter(r => r.kind === 'TEST').map(r => r.id),
        totalPrice: this.totalPrice,
        testCodes: this.allTestCodes
      });
    },
    async load () {
      this.loading = true; this.error = '';
      try {
        const res = await this.$api.orderMatrix();
        this.rows = this.flatten(res).map(r => this.normalize(r));
        await this.fillTubes();
      } catch (e) {
        if (e.apiStatus === 404) await this.buildFallback();
        else if (!e.isOffline) this.error = e.userMessage;
        else this.rows = [];
      } finally { this.loading = false; }
      this.loadFavorites();
    },
    flatten (res) {
      if (Array.isArray(res)) return res;
      if (!res) return [];
      if (res.rows || res.items) return res.rows || res.items;
      const out = []; const seen = new Set();
      const add = (r, isProfile, sectionName) => {
        if (!r) return;
        const key = (isProfile ? 'P:' : 'T:') + r.id;
        if (seen.has(key)) return;
        seen.add(key);
        out.push({ ...r, kind: isProfile ? 'PROFILE' : 'TEST', section: r.labSectionName || sectionName || _tr('Інше'), category: '' });
      };
      (res.sections || []).forEach(s => (s.categories || []).forEach(c => (c.tests || []).forEach(t => add(t, false, s.sectionName))));
      if (res.other) (res.other.tests || []).forEach(t => add(t, false, _tr('Інше')));
      const profiles = res.allProfiles || [];
      profiles.forEach(p => add(p, true, _tr('Профілі')));
      if (!profiles.length) {
        (res.sections || []).forEach(s => (s.categories || []).forEach(c => (c.profiles || []).forEach(p => add(p, true, s.sectionName))));
        if (res.other) (res.other.profiles || []).forEach(p => add(p, true, _tr('Профілі')));
      }
      return out;
    },
    async fillTubes () {
      if (!this.rows.some(r => r.kind === 'TEST' && r.biomaterialName && !r.tubeName)) return;
      try {
        await this.$store.dispatch('dictionaries/loadMany', ['biomaterials', 'tube-types']);
        const g = n => this.$store.getters['dictionaries/items'](n);
        const bios = g('biomaterials'); const tubes = g('tube-types');
        this.rows = this.rows.map(r => {
          if (r.tubeName || !r.biomaterialName) return r;
          const bio = bios.find(b => b.name === r.biomaterialName);
          const tube = tubes.find(tt => bio && bio.defaultContainer && (tt.code === bio.defaultContainer || tt.name === bio.defaultContainer));
          return tube ? { ...r, tubeName: tube.name, tubeColor: r.tubeColor || tube.colorCode, orderOfDrawIndex: r.orderOfDrawIndex || tube.orderOfDrawIndex } : r;
        });
      } catch (e) { }
    },
    normalize (r) {
      const kind = (r.kind || r.type || (r.memberTestIds || r.items ? 'PROFILE' : 'TEST')).toUpperCase();
      return {
        ...r,
        kind,
        key: `${kind}:${r.id}`,
        memberTestIds: r.memberTestIds || (r.items || []).map(i => i.testId),
        memberTestCodes: r.memberTestCodes || (r.items || []).map(i => i.testCode).filter(Boolean),
        memberTestNames: r.memberTestNames || (r.items || []).filter(i => i.testCode).map(i => i.testName || i.testCode),
        tubeColor: r.tubeColor || r.tubeColorCode || (r.tube && r.tube.colorCode),
        tubeName: r.tubeName || (r.tube && r.tube.name),
        turnaroundHours: r.turnaroundHours || r.tatHours || null,
        biomaterialName: r.biomaterialName || (typeof r.biomaterial === 'string' ? r.biomaterial : (r.biomaterial && r.biomaterial.name)) || null
      };
    },
    async buildFallback () {
      await this.$store.dispatch('dictionaries/loadMany', ['profiles', 'tests', 'biomaterials', 'tube-types']);
      const g = n => this.$store.getters['dictionaries/items'](n);
      const bios = g('biomaterials'); const tubes = g('tube-types'); const tests = g('tests');
      const testRow = t => {
        const bio = bios.find(b => b.id === t.biomaterialTypeId);
        const tube = tubes.find(tt => bio && (tt.code === bio.defaultContainer || tt.name === bio.defaultContainer));
        return this.normalize({ kind: 'TEST', id: t.id, code: t.code, name: t.name, section: t.section || this.sectionOf(t.category), category: t.category, biomaterialName: bio && bio.name, tubeName: tube && tube.name, tubeColor: tube && tube.colorCode, orderOfDrawIndex: tube && tube.orderOfDrawIndex, price: t.price, turnaroundHours: t.turnaroundHours });
      };
      const profileRow = p => this.normalize({ kind: 'PROFILE', id: p.id, code: p.code, name: p.name, section: p.section || this.sectionOf(p.category), category: p.category, price: p.price, turnaroundHours: p.turnaroundHours, memberTestIds: (p.items || []).map(i => i.testId), memberTestCodes: (p.items || []).map(i => (tests.find(t => t.id === i.testId) || {}).code).filter(Boolean) });
      this.rows = [...g('profiles').filter(p => p.isActive !== false).map(profileRow), ...tests.filter(t => t.isActive !== false).map(testRow)];
    },
    sectionOf (category) {
      const c = (category || '').toLowerCase();
      if (c.includes('біохім')) return _tr('Біохімія');
      if (c.includes('гемат')) return _tr('Гематологія');
      if (c.includes('гормон') || c.includes('імун')) return _tr('Імунохімія');
      if (c.includes('коагул')) return _tr('Коагулологія');
      if (c.includes('сеч')) return _tr('Сеча');
      if (c.includes('мікроб')) return _tr('Мікробіологія');
      if (c.includes('патог') || c.includes('гістол')) return _tr('Патогістологія');
      if (c.includes('цитол')) return _tr('Цитологія');
      return category || _tr('Інше');
    },
    async loadFavorites () {
      if (!this.employeeId) return;
      try {
        const res = await this.$api.orderMatrixFavorites(this.employeeId);
        const list = Array.isArray(res) ? res : (res && (res.items || res.keys || res.favorites)) || [];
        const keys = [];
        list.forEach(f => {
          if (typeof f === 'string') keys.push(f);
          else if (f.profileIds || f.testIds) { (f.profileIds || []).forEach(id => keys.push(`PROFILE:${id}`)); (f.testIds || []).forEach(id => keys.push(`TEST:${id}`)); } else keys.push(`${(f.kind || 'TEST').toUpperCase()}:${f.id}`);
        });
        this.favorites = keys;
      } catch (e) { /* 404 — обраного ще немає */ }
    },
    async toggleFavorite (r) {
      this.favorites = this.isFavorite(r) ? this.favorites.filter(k => k !== r.key) : [...this.favorites, r.key];
      try {
        const ids = prefix => this.favorites.filter(k => k.startsWith(prefix)).map(k => k.slice(prefix.length));
        await this.$api.saveOrderMatrixFavorites(this.employeeId, this.favorites.length ? [{ name: 'Обране', profileIds: ids('PROFILE:'), testIds: ids('TEST:'), displayOrder: 1 }] : []);
      } catch (e) { this.$q.notify({ type: 'warning', message: (_tr('Обране не збережено на сервері:') + ' ') + (e.userMessage || '') }); }
    }
  }
};
</script>

<style lang="stylus" scoped>
.matrix-scroll
  overflow auto
.matrix-table
  thead th
    position sticky
    top 0
    z-index 1
    background #f8fafc
.matrix-section td
  background #e8eef5
  font-weight 700
  color #1e3a5f
  text-transform uppercase
  font-size 12px
  letter-spacing .04em
.matrix-category td
  background #f8fafc
  font-weight 600
  color #475569
  font-size 12px
.matrix-row--selected td
  background #dce7f2 !important
.matrix-row--profile td
  font-weight 600
</style>
