<template>
  <div class="access-page" data-testid="accessRightsPage">
    <page-header :title="$tr('Права доступу')" icon="fas fa-user-lock" :subtitle="$tr('Підрозділи лабораторії, групи функцій, окремі звіти й дії з довідниками — поверх прав операцій профілів безпеки ролей')" :breadcrumbs="[{ label: $tr('Адміністрування') }, { label: $tr('Права доступу') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="access-refresh" @click="load" />
    </page-header>

    <q-banner dense rounded class="bg-blue-1 text-grey-9 q-mb-sm">
      <q-icon name="info" color="primary" />
      {{ $tr('Права операцій профілів не змінюються: тут задається,') }} <b>{{ $tr('до чого саме') }}</b> {{ $tr('вони застосовуються. Ролі співробітника задаються в «Співробітники»; правило діє, якщо його має будь-яка з ролей співробітника. Адміністратор лабораторії обмежень не має. Якщо для звіту, довідника чи групи функцій правил немає — діє звичайна політика ролей.') }}
    </q-banner>

    <q-tabs v-model="tab" dense align="left" class="text-primary" active-color="primary" indicator-color="primary" data-guide-id="access-tabs">
      <q-tab name="employees" icon="people" :label="$tr('Співробітники')" data-guide-id="access-tab-employees" />
      <q-tab name="reports" icon="description" :label="$tr('Звіти')" data-guide-id="access-tab-reports" />
      <q-tab name="dictionaries" icon="menu_book" :label="$tr('Довідники')" data-guide-id="access-tab-dictionaries" />
      <q-tab name="sections" icon="science" :label="$tr('Підрозділи за ролями')" data-guide-id="access-tab-sections" />
      <q-tab name="groups" icon="workspaces" :label="$tr('Групи функцій')" data-guide-id="access-tab-groups" data-testid="accessTabGroups" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated keep-alive>
      <!-- Співробітники: ролі (з картки співробітника) і підрозділи -->
      <q-tab-panel name="employees" class="q-pa-none q-pt-sm">
        <q-table :data="employees" :columns="employeeColumns" row-key="id" dense flat bordered :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Співробітників немає')" data-guide-id="access-employees-table" data-testid="accessEmployeesTable">
          <template v-slot:body-cell-labRoles="props">
            <q-td :props="props">
              <q-chip v-for="r in props.row.labRoles" :key="r" dense square color="blue-1" text-color="blue-10">{{ roleLabel(r) }}</q-chip>
              <span v-if="!props.row.labRoles.length" class="text-grey-6">—</span>
            </q-td>
          </template>
          <template v-slot:body-cell-sectionIds="props">
            <q-td :props="props">
              <q-chip v-for="s in props.row.sectionIds" :key="s" dense square color="teal-1" text-color="teal-10">{{ sectionName(s) }}</q-chip>
              <span v-if="!props.row.sectionIds.length" class="text-grey-6">{{ $tr('усі підрозділи') }}</span>
            </q-td>
          </template>
          <template v-slot:body-cell-actions="props">
            <q-td :props="props" auto-width>
              <q-btn flat dense round icon="edit" color="primary" :data-testid="'accessEdit-' + props.row.fullName" data-guide-id="access-employee-edit" @click="openEmployee(props.row)"><q-tooltip>{{ $tr('Підрозділи співробітника') }}</q-tooltip></q-btn>
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Звіти -->
      <q-tab-panel name="reports" class="q-pa-none q-pt-sm">
        <resource-rules :resources="reportResources" :rules="rules" type="REPORT" :roles="roles" :flags="['canRead']" :hint="$tr('Звіт без правил доступний усім, кому його відкриває політика ролей. Якщо вказано ролі — звіт бачать лише вони (в меню звітів решта його не побачить, а запит повертає 403).')" data-guide-id="access-reports" @save="saveResource" />
      </q-tab-panel>

      <!-- Довідники -->
      <q-tab-panel name="dictionaries" class="q-pa-none q-pt-sm">
        <resource-rules :resources="dictionaryResources" :rules="rules" type="DICTIONARY" :roles="roles" :flags="['canRead', 'canCreate', 'canUpdate', 'canDelete']" :hint="$tr('Дії з даними довідника: перегляд, створення, зміна, видалення. Якщо правила задано — решта ролей довідник не бачить. Дію додатково перевіряє право операції профілю.')" data-guide-id="access-dictionaries" @save="saveResource" />
      </q-tab-panel>

      <!-- Підрозділи за ролями -->
      <q-tab-panel name="sections" class="q-pa-none q-pt-sm">
        <resource-rules :resources="sectionResources" :rules="rules" type="SECTION" :roles="roles" :flags="['canRead']" :hint="$tr('Роль, для якої вказано підрозділи, бачить у робочому столі й чергах лише їх. Правила окремого співробітника (вкладка «Співробітники») мають пріоритет над правилами ролі.')" data-guide-id="access-sections" @save="saveResource" />
      </q-tab-panel>

      <!-- Групи функцій: партії, мікробіологія, патоморфологія, калібрування, ВКЯ, реагенти -->
      <q-tab-panel name="groups" class="q-pa-none q-pt-sm">
        <resource-rules :resources="groupResources" :rules="rules" type="GROUP" :roles="roles" :flags="['canRead', 'canCreate', 'canUpdate', 'canDelete']" :hint="$tr('Групи функцій: партії, мікробіологія, патоморфологія, обладнання й калібрування, ВКЯ, реагенти. Якщо для групи вказано ролі — решта ролей не має до неї доступу (перегляд — прапорець «читання»; будь-яка зміна даних — прапорці створення/зміни/видалення). Без правил діє звичайна політика ролей.')" data-guide-id="access-groups" data-testid="accessGroups" @save="saveResource" />
      </q-tab-panel>
    </q-tab-panels>

    <!-- Картка співробітника -->
    <q-dialog v-model="dialog" persistent>
      <q-card style="min-width: 520px; max-width: 95vw" data-guide-id="access-employee-dialog" data-testid="accessEmployeeDialog">
        <q-card-section class="text-h6">{{ form.fullName }}</q-card-section>
        <q-card-section class="q-pt-none">
          <div class="text-caption text-grey-7 q-mb-xs">{{ $tr('Ролі:') }} <b>{{ rolesText(form.labRoles) }}</b> {{ $tr('(змінюються у «Співробітники»)') }}</div>
          <q-select v-model="form.sectionIds" :options="sectionOptions" emit-value map-options multiple use-chips dense outlined class="q-mt-md" :label="$tr('Підрозділи лабораторії')" :hint="$tr('Порожньо — усі підрозділи')" data-guide-id="access-sections-select" data-testid="accessSections" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" data-guide-id="access-employee-save" data-testid="accessEmployeeSave" @click="saveEmployee" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';

import ResourceRules from '../../components/admin/ResourceRulesEditor.vue';

export default {
  name: 'AccessRightsPage',
  components: { ResourceRules },
  mixins: [apiMixin],
  data () {
    return {
      tab: 'employees',
      employees: [],
      rules: [],
      catalog: { roles: [], sections: [], reports: [], dictionaries: [], groups: [] },
      dialog: false,
      saving: false,
      form: { id: null, fullName: '', labRoles: [], sectionIds: [] },
      employeeColumns: [
        { name: 'fullName', label: _tr('Співробітник'), field: 'fullName', align: 'left', sortable: true },
        { name: 'labRoles', label: _tr('Ролі'), field: 'labRoles', align: 'left' },
        { name: 'sectionIds', label: _tr('Підрозділи'), field: 'sectionIds', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ]
    };
  },
  computed: {
    roles () { return this.catalog.roles || []; },
    sectionOptions () { return (this.catalog.sections || []).map(s => ({ value: s.id, label: `${s.name} (${s.code})` })); },
    reportResources () { return (this.catalog.reports || []).map(r => ({ value: r.type, label: r.title })); },
    dictionaryResources () { return (this.catalog.dictionaries || []).map(d => ({ value: d, label: d })); },
    groupResources () { return (this.catalog.groups || []).map(g => ({ value: g.code, label: g.title })); },
    sectionResources () { return (this.catalog.sections || []).map(s => ({ value: s.id, label: s.name })); }
  },
  created () { this.load(); },
  methods: {
    /** Назва ролі з каталогу (профілі безпеки MedLink) */
    roleLabel (code) { const r = this.roles.find(x => x.code === code); return r ? r.name : code; },
    rolesText (codes) { return (codes || []).map(c => this.roleLabel(c)).join(', ') || '—'; },
    sectionName (id) { const s = (this.catalog.sections || []).find(x => x.id === id); return s ? s.name : id; },
    async load () {
      this.loading = true;
      const [emps, rules] = await Promise.all([
        this.callApi(() => this.$api.accessEmployees(), { loading: false }),
        this.callApi(() => this.$api.accessRules(), { loading: false })
      ]);
      if (emps) this.employees = emps;
      if (rules) { this.rules = rules.rules || []; this.catalog = rules.catalog || this.catalog; }
      this.loading = false;
    },
    openEmployee (row) {
      this.form = { id: row.id, fullName: row.fullName, labRoles: [...row.labRoles], sectionIds: [...row.sectionIds] };
      this.dialog = true;
    },
    async saveEmployee () {
      this.saving = true;
      const res = await this.callApi(() => this.$api.saveAccessEmployee(this.form.id, { sectionIds: this.form.sectionIds }), { loading: false, success: _tr('Права співробітника збережено') });
      this.saving = false;
      if (res) { this.dialog = false; this.load(); }
    },
    async saveResource (body) {
      const res = await this.callApi(() => this.$api.saveAccessRules(body), { loading: false, success: body.rules.length ? _tr('Правила збережено') : _tr('Обмеження знято') });
      if (res) this.load();
    }
  }
};
</script>

