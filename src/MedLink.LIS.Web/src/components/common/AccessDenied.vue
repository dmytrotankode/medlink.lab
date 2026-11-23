<template>
  <div class="column items-center q-pa-xl" data-testid="accessDenied">
    <q-icon :name="moduleOff ? 'extension_off' : 'lock'" size="56px" color="grey-5" />
    <div class="text-h6 text-grey-8 q-mt-md">{{ text.title }}</div>
    <div class="text-body2 text-grey-7 q-mt-sm text-center" style="max-width: 480px">{{ text.message }}</div>
    <div v-if="roleName && !moduleOff" class="text-caption text-grey-6 q-mt-sm">Ваша роль: {{ roleName }}</div>
    <q-btn unelevated color="primary" icon="home" :label="text.button" class="q-mt-md" :to="{ name: 'lab-dashboard' }" />
  </div>
</template>

<script>
import { mapGetters } from 'vuex';
import { ROLE } from '../../utils/statuses';
import { ACCESS_DENIED_TEXT, MODULE_DISABLED_TEXT, routeModuleEnabled } from '../../utils/menuAccess';

export default {
  name: 'AccessDenied',
  computed: {
    ...mapGetters('context', ['currentRole']),
    moduleOff () { return !routeModuleEnabled(this.$route && this.$route.name, this.$store.getters['context/modules']); },
    text () { return this.moduleOff ? { ...MODULE_DISABLED_TEXT, button: ACCESS_DENIED_TEXT.button } : ACCESS_DENIED_TEXT; },
    roleName () { return this.currentRole ? (ROLE[this.currentRole] || '') : ''; }
  }
};
</script>
