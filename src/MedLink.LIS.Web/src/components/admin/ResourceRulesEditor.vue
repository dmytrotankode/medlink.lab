<template>
  <div class="row q-col-gutter-md">
    <div class="col-12 col-md-4">
      <q-input v-model="filter" dense outlined clearable :label="$tr('Пошук')" />
      <q-list dense bordered separator class="q-mt-sm access-resources">
        <q-item v-for="o in options" :key="o.value" clickable :active="code === o.value" active-class="bg-blue-1" :data-testid="'accessResource-' + o.value" @click="code = o.value">
          <q-item-section>
            <q-item-label>{{ o.label }}</q-item-label>
            <q-item-label caption>{{ o.value }}</q-item-label>
          </q-item-section>
          <q-item-section v-if="restricted.includes(o.value)" side><q-icon name="lock" color="orange"><q-tooltip>{{ $tr('Є обмеження доступу') }}</q-tooltip></q-icon></q-item-section>
        </q-item>
      </q-list>
    </div>
    <div class="col-12 col-md-8">
      <div v-if="!code" class="text-grey-7">{{ $tr('Оберіть ресурс зліва') }}</div>
      <template v-else>
        <div class="text-caption text-grey-8 q-mb-sm">{{ hint }}</div>
        <q-markup-table dense flat bordered>
          <thead>
            <tr>
              <th class="text-center">{{ $tr('Дозволено') }}</th>
              <th class="text-left">{{ $tr('Роль') }}</th>
              <th v-for="f in flags" :key="f">{{ flagLabel(f) }}</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in rows" :key="r.role">
              <td class="text-center"><q-checkbox v-model="r.enabled" dense :data-testid="'accessRole-' + r.role" /></td>
              <td>{{ r.name }}</td>
              <td v-for="f in flags" :key="f" class="text-center"><q-checkbox v-model="r[f]" dense :disable="!r.enabled" /></td>
            </tr>
          </tbody>
        </q-markup-table>
        <div class="q-mt-sm">
          <q-btn unelevated color="primary" :label="$tr('Зберегти правила')" data-testid="accessSaveRules" data-guide-id="access-save-rules" @click="save" />
          <q-btn flat color="negative" :label="$tr('Зняти обмеження')" class="q-ml-sm" data-guide-id="access-clear-rules" @click="clear" />
        </div>
      </template>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
/** Редактор правил доступу одного типу ресурсів (звіт, довідник, підрозділ, група функцій): вибір ресурсу + таблиця «роль × дії» (FR-TND-014) */
export default {
  name: 'ResourceRulesEditor',
  props: {
    resources: { type: Array, default: () => [] },
    rules: { type: Array, default: () => [] },
    type: { type: String, required: true },
    roles: { type: Array, default: () => [] },
    flags: { type: Array, default: () => [] },
    hint: { type: String, default: '' }
  },
  data () { return { code: null, rows: [], filter: '' }; },
  computed: {
    options () {
      const f = (this.filter || '').toLowerCase();
      return this.resources.filter(r => !f || r.label.toLowerCase().includes(f) || String(r.value).toLowerCase().includes(f));
    },
    restricted () { return this.rules.filter(r => r.resourceType === this.type).map(r => r.resourceCode); }
  },
  watch: {
    code () { this.fill(); },
    rules () { this.fill(); }
  },
  methods: {
    fill () {
      const mine = this.rules.filter(r => r.resourceType === this.type && r.resourceCode === this.code && r.subjectType === 'ROLE');
      this.rows = this.roles.map(role => {
        const rule = mine.find(r => r.subjectId === role.code);
        return { role: role.code, name: role.name, enabled: !!rule, canRead: rule ? rule.canRead : true, canCreate: rule ? rule.canCreate : false, canUpdate: rule ? rule.canUpdate : false, canDelete: rule ? rule.canDelete : false };
      });
    },
    flagLabel (f) { return { canRead: _tr('Перегляд'), canCreate: _tr('Створення'), canUpdate: _tr('Зміна'), canDelete: _tr('Видалення') }[f]; },
    save () {
      const rules = this.rows.filter(r => r.enabled).map(r => ({ subjectType: 'ROLE', subjectId: r.role, canRead: r.canRead, canCreate: r.canCreate, canUpdate: r.canUpdate, canDelete: r.canDelete }));
      this.$emit('save', { resourceType: this.type, resourceCode: this.code, rules });
    },
    clear () {
      this.rows.forEach(r => { r.enabled = false; });
      this.save();
    }
  }
};
</script>

<style scoped>
.access-resources { max-height: 480px; overflow-y: auto; }
</style>
