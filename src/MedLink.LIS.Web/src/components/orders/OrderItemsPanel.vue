<template>
  <div class="medlink-card q-mb-md" data-testid="orderItemsPanel">
    <div class="medlink-card__title">
      <span><q-icon name="assignment" class="q-mr-xs" />{{ $tr('Призначення МІС') }}<span v-if="order.misReferralNumber"> · {{ order.misReferralNumber }}</span></span>
      <span>
        <q-badge v-if="order.packageCode" color="purple-5" class="q-mr-sm" :label="$tr('Пакет: {0}{1}', [packageTitle, order.packageChangedByDoctor ? (' ' + $tr('(змінено лікарем)')) : ''])" />
        <q-badge :color="distColor" :label="distLabel" />
      </span>
    </div>
    <div class="q-pa-sm">
      <div class="text-caption text-grey-7 q-mb-xs">
        {{ order.referralContext === 'INPATIENT' ? $tr('Стаціонар') : $tr('Амбулаторія') }}<span v-if="order.requestingDepartmentName"> · {{ order.requestingDepartmentName }}</span>
        <span v-if="bed"> · {{ bed }}</span><span v-if="order.plannedCollectionAt"> {{ $tr('· планове взяття {0}', [_f('datetime')(order.plannedCollectionAt)]) }}</span>
      </div>
      <q-markup-table dense flat bordered>
        <thead><tr><th class="text-left">№</th><th class="text-left">{{ $tr('Послуга ЄСОЗ') }}</th><th class="text-left">{{ $tr('Обрані показники') }}</th><th class="text-left">{{ $tr('Не обрані') }}</th><th class="text-left">{{ $tr('Хто обрав') }}</th><th class="text-left">{{ $tr('Стан') }}</th></tr></thead>
        <tbody>
          <tr v-for="(i, n) in order.items" :key="i.id">
            <td>{{ i.packageItemNo || n + 1 }}</td>
            <td><b>{{ i.interventionName || '—' }}</b></td>
            <td>{{ names(i.selected) || '—' }}<div v-if="i.autoAdded && i.autoAdded.length" class="text-caption text-orange-9">{{ $tr('автододано: {0}', [names(i.autoAdded)]) }}</div></td>
            <td class="text-grey-6">{{ names(i.notOrdered) }}</td>
            <td class="text-caption">{{ sourceLabel(i.selectionSource) }}</td>
            <td><q-badge :color="itemColor(i.status)" :label="itemLabel(i.status)" /></td>
          </tr>
        </tbody>
      </q-markup-table>
      <div v-if="order.distributionStatus && order.distributionStatus !== 'CONFIRMED' && order.distributionStatus !== 'NONE'" class="row justify-end q-mt-sm">
        <q-btn flat dense color="primary" icon="call_split" :label="$tr('Розподіл по аналізаторах')" :to="{ name: 'lab-incoming-referrals', query: { order: order.id } }" />
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
const ITEM = { ACTIVE: [_tr('В роботі'), 'primary'], DONE: [_tr('Виконано'), 'positive'], CANCELLED: [_tr('Скасовано'), 'grey-6'], UNMAPPED: [_tr('Не співставлено'), 'orange-8'], NEEDS_SELECTION: [_tr('Потрібен вибір'), 'negative'] };
const DIST = { PROPOSED: [_tr('Розподіл: пропозиція'), 'orange-7'], CONFIRMED: [_tr('Розподіл підтверджено'), 'positive'], NEEDS_SELECTION: [_tr('Потрібен вибір показників'), 'negative'], NONE: [_tr('Розподіл автоматичний'), 'grey-6'] };

export default {
  name: 'OrderItemsPanel',
  props: { order: { type: Object, required: true } },
  created () {
    this.$store.dispatch('dictionaries/load', { name: 'tests', params: { pageSize: 500 } }).catch(() => {});
  },
  computed: {
    packageTitle () { return String(this.order.packageName || this.order.packageCode || '').replace(/CITO/g, _tr('терміново')); },
    testNames () {
      const m = {};
      for (const t of this.$store.getters['dictionaries/items']('tests')) m[t.code] = t.shortName || t.name;
      return m;
    },
    bed () { return [this.order.ward && _tr('пал. {0}', [this.order.ward]), this.order.room && _tr('к. {0}', [this.order.room]), this.order.bed && _tr('ліжко {0}', [this.order.bed])].filter(Boolean).join(', '); },
    distLabel () { return (DIST[this.order.distributionStatus] || [this.order.distributionStatus])[0]; },
    distColor () { return (DIST[this.order.distributionStatus] || [null, 'grey-6'])[1]; }
  },
  methods: {
    names (codes) { return (codes || []).map(c => this.testNames[c] || c).join(', '); },
    itemLabel (s) { return (ITEM[s] || [s])[0]; },
    itemColor (s) { return (ITEM[s] || [s, 'grey-6'])[1]; },
    sourceLabel (s) { return { FIXED: _tr('фіксований склад'), REFERRING_DOCTOR: _tr('лікар, що направив'), REGISTRAR: _tr('реєстратор'), LAB_DOCTOR: _tr('лікар-лаборант'), PACKAGE: _tr('пакет') }[s] || s || '—'; }
  }
};
</script>
