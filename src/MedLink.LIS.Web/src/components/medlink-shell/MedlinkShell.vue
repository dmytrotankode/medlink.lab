<template>
  <div v-if="enabled" class="medlink-shell" data-testid="medlinkShell">
    <div class="medlink-shell__logo" data-testid="shellLogo">
      <q-icon name="local_hospital" size="18px" />
      <span>{{ $tr('МедЛінк') }}</span>
      <q-tooltip>{{ $tr('Заглушка логотипа МІС. Шапку й головне меню надає МІС.') }}</q-tooltip>
    </div>

    <nav class="medlink-shell__menu" :aria-label="$tr('Умовне головне меню МІС')">
      <span v-for="m in stubItems" :key="m" class="medlink-shell__item medlink-shell__item--stub">
        {{ m }}
        <q-tooltip>{{ $tr('Розділ МІС (заглушка)') }}</q-tooltip>
      </span>
      <span class="medlink-shell__item medlink-shell__item--active" data-testid="shellLabTile">
        <q-icon name="fas fa-flask" size="12px" class="q-mr-xs" />{{ $tr('Лабораторія') }}
        <q-tooltip>{{ $tr('Плитка модуля: відкриває {0} у тій самій вкладці (вхід через Identity МедЛінк).', [labUrl]) }}</q-tooltip>
      </span>
    </nav>

    <q-space />

    <label class="medlink-shell__toggle gt-sm" data-testid="shellHintsToggle">
      <q-toggle :value="hintsUser" dense size="xs" @input="setHints" />
      <span>{{ $tr('Підписи вбудовування') }}</span>
      <q-tooltip>{{ $tr('Показувати значки «Ця частина належить МедЛінк» на екранах лабораторії') }}</q-tooltip>
    </label>

    <div class="medlink-shell__user" data-testid="shellUser">
      <q-icon name="account_circle" size="20px" />
      <div class="column no-wrap" style="line-height: 1.1">
        <span class="ellipsis" style="max-width: 200px">{{ shellUserName }}</span>
        <span class="medlink-shell__sub ellipsis" style="max-width: 200px">{{ profileLine }}</span>
      </div>
      <q-tooltip max-width="320px">{{ $tr('Вибір профілю й організації — в МІС (перемикач профілів). Особа — з токена Identity (sub).') }}</q-tooltip>
    </div>

    <q-btn flat dense no-caps icon="logout" :label="$tr('Вийти')" size="sm" class="medlink-shell__logout" data-testid="shellLogout" @click="$emit('logout')">
      <q-tooltip>{{ $tr('Вихід із Identity МедЛінк') }}</q-tooltip>
    </q-btn>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { mapGetters, mapState } from 'vuex';

export default {
  name: 'MedlinkShell',
  data () {
    return { stubItems: [_tr('Пацієнти'), _tr('Декларації'), _tr('Прийоми'), _tr('Направлення'), _tr('Рецепти'), _tr('Звіти')] };
  },
  computed: {
    ...mapGetters('context', ['currentEmployee', 'currentRoleLabel', 'labName']),
    ...mapGetters('context', { enabled: 'shellEnabled' }),
    ...mapState('context', ['hintsUser', 'userName', 'user']),
    labUrl () { return process.env.VUE_ROUTER_BASE || '/'; },
    shellUserName () {
      const e = this.currentEmployee;
      return (e && (e.fullName || e.name)) || (this.user && this.user.employeeCaption) || this.userName || '—';
    },
    profileLine () {
      const role = this.currentRoleLabel;
      return [role, this.labName].filter(Boolean).join(' · ');
    }
  },
  methods: {
    setHints (v) { this.$store.commit('context/SET_HINTS_USER', v); }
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
