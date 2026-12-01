<template>
  <div class="employees-page" data-testid="employeesPage">
    <page-header :title="$tr('Співробітники')" icon="fas fa-users" :subtitle="$tr('org_employee: ПІБ, посада, лабораторна роль (задає профіль безпеки і права співробітника), відділення. Перемикач «Працюю як…» використовує цей список.')" :breadcrumbs="[{ label: $tr('Адміністрування') }, { label: $tr('Співробітники') }]" />
    <dictionary-crud-table name="employees" :allow-import="false" @loaded="$store.dispatch('context/loadEmployees')" />
  </div>
</template>

<script>
import DictionaryCrudTable from '../dictionaries/DictionaryCrudTable.vue';
import { ROLE } from '../../utils/statuses';

export default {
  name: 'EmployeesAdmin',
  components: { DictionaryCrudTable },
  computed: { roles () { return Object.values(ROLE).join(', '); } }
};
</script>
