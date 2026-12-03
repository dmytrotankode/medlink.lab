<template>
  <div v-if="enabled" class="medlink-shell" data-testid="medlinkShell">
    <div class="medlink-shell__logo" data-testid="shellLogo">
      <q-icon name="local_hospital" size="18px" />
      <span>{{ $tr('МедЛінк') }}</span>
    </div>

    <nav class="medlink-shell__menu">
      <span class="medlink-shell__item medlink-shell__item--active" data-testid="shellLabTile">
        <q-icon name="fas fa-flask" size="12px" class="q-mr-xs" />{{ $tr('Лабораторія') }}
      </span>
    </nav>

    <q-space />


    <div class="medlink-shell__user" data-testid="shellUser">
      <q-icon name="account_circle" size="20px" />
      <div class="column no-wrap" style="line-height: 1.1">
        <span class="ellipsis" style="max-width: 200px">{{ shellUserName }}</span>
        <span class="medlink-shell__sub ellipsis" style="max-width: 200px">{{ profileLine }}</span>
      </div>
    </div>

    <q-btn flat dense no-caps icon="logout" :label="$tr('Вийти')" size="sm" class="medlink-shell__logout" data-testid="shellLogout" @click="$emit('logout')" />
  </div>
</template>

<script>
import { mapGetters, mapState } from 'vuex';

export default {
  name: 'MedlinkShell',
  computed: {
    ...mapGetters('context', ['currentEmployee', 'currentRoleLabel', 'labName']),
    ...mapGetters('context', { enabled: 'shellEnabled' }),
    ...mapState('context', ['userName', 'user']),
    /** До завантаження користувача (старт SPA, перезавантаження сторінки) рядок порожній — без «Не авторизовано» і типової назви лабораторії. */
    shellUserName () {
      const e = this.currentEmployee;
      if (e && (e.fullName || e.name)) return e.fullName || e.name;
      if (!this.user) return '';
      return this.user.employeeCaption || this.userName || '—';
    },
    profileLine () {
      if (!this.user && !this.currentEmployee) return '';
      const role = this.currentRoleLabel;
      return [role, this.labName].filter(Boolean).join(' · ');
    }
  }
};
</script>

<style lang="stylus">
.medlink-shell
  display flex
  align-items center
  gap 14px
  min-height 32px
  padding 0 12px
  background #2b3a4a
  color #e8eef4
  font-size 12.5px
  border-bottom 1px dashed #7d8da0
  &__logo
    display flex
    align-items center
    gap 5px
    font-weight 700
    letter-spacing .3px
  &__menu
    display flex
    gap 2px
    overflow hidden
  &__item
    padding 6px 9px
    border-radius 3px
    white-space nowrap
    &--stub
      color #aebccb
    &--active
      background #1565c0
      color #fff
      font-weight 600
  &__toggle
    display flex
    align-items center
    gap 4px
    cursor pointer
    color #aebccb
    font-size 11.5px
  &__user
    display flex
    align-items center
    gap 6px
  &__sub
    font-size 10.5px
    color #aebccb
  &__logout
    color #e8eef4
@media (max-width: 1100px)
  .medlink-shell__menu .medlink-shell__item--stub
    display none
</style>
