<template>
  <div data-testid="citoSlaRules">
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <q-markup-table flat bordered dense class="q-mb-sm">
      <thead>
        <tr>
          <th class="text-left">{{ $t('Cito.Rules.Kind') }}</th>
          <th class="text-left">{{ $t('Cito.Rules.Scope') }}</th>
          <th class="text-left" style="width: 140px">{{ $t('Cito.Rules.Minutes') }}</th>
          <th class="text-left" style="width: 90px">{{ $t('Cito.Rules.Active') }}</th>
          <th style="width: 48px" />
        </tr>
      </thead>
      <tbody>
        <tr v-for="(r, i) in rows" :key="i">
          <td><q-select v-model="r.kind" :options="kindOptions" emit-value map-options dense borderless /></td>
          <td>
            <q-select v-if="r.kind === 'DEPARTMENT'" v-model="r.departmentId" :options="departmentOptions" emit-value map-options dense borderless use-input @filter="filterDepartments" />
            <q-select v-else-if="r.kind === 'CATEGORY'" v-model="r.category" :options="categories" dense borderless />
            <span v-else class="text-grey-7">{{ $t('Cito.Rules.AllOrders') }}</span>
          </td>
          <td><q-input v-model.number="r.minutes" type="number" min="5" max="1440" dense borderless /></td>
          <td><q-toggle v-model="r.isActive" dense /></td>
          <td><q-btn flat dense round icon="delete" color="grey-7" @click="rows.splice(i, 1)" /></td>
        </tr>
        <tr v-if="!rows.length"><td colspan="5" class="text-grey-7">{{ $t('Cito.Rules.Empty', { minutes: builtIn }) }}</td></tr>
      </tbody>
    </q-markup-table>
    <div class="row q-gutter-sm">
      <q-btn flat no-caps color="primary" icon="add" :label="$t('Cito.Rules.Add')" @click="add" />
      <q-space />
      <q-btn color="primary" no-caps :label="$t('Cito.Rules.Save')" :loading="saving" data-testid="citoRulesSave" @click="save" />
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';

export default {
  name: 'CitoSlaRules',
  mixins: [apiMixin],
  data () { return { rows: [], categories: [], departments: [], departmentFilter: '', builtIn: 45, saving: false }; },
  computed: {
    kindOptions () {
      return [
        { value: 'DEFAULT', label: this.$t('Cito.Rules.KindDefault') },
        { value: 'DEPARTMENT', label: this.$t('Cito.Rules.KindDepartment') },
        { value: 'CATEGORY', label: this.$t('Cito.Rules.KindCategory') }
      ];
    },
    departmentOptions () {
      const f = this.departmentFilter.toLowerCase();
      return this.departments.filter(d => !f || (d.name || '').toLowerCase().includes(f)).map(d => ({ value: d.id, label: d.name }));
    }
  },
  created () { this.load(); },
  methods: {
    apply (res) {
      if (!res) return;
      this.rows = (res.items || []).map(r => ({ kind: r.kind, departmentId: r.departmentId, category: r.category, minutes: r.minutes, isActive: r.isActive, note: r.note }));
      this.categories = res.categories || [];
      this.departments = res.departments || [];
      this.builtIn = res.builtInMinutes || 45;
    },
    async load () { this.apply(await this.callApi(() => this.$api.citoSlaRules())); },
    filterDepartments (val, update) { update(() => { this.departmentFilter = val || ''; }); },
    add () { this.rows.push({ kind: 'CATEGORY', departmentId: null, category: this.categories[0] || null, minutes: 60, isActive: true, note: null }); },
    async save () {
      this.saving = true;
      try {
        const res = await this.callApi(() => this.$api.citoSlaRulesSave(this.rows));
        if (res !== undefined) { this.apply(res); this.$q.notify({ type: 'positive', message: this.$t('Cito.Rules.Saved') }); }
      } finally { this.saving = false; }
    }
  }
};
</script>
