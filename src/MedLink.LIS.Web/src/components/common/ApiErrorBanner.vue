<template>
  <q-banner v-if="offline || message" dense rounded class="api-error-banner q-mb-md" :class="bannerClass" :data-testid="offlineMode ? 'offlineModeBanner' : null">
    <template v-slot:avatar>
      <q-icon :name="offline ? 'cloud_off' : 'error_outline'" :color="offlineMode ? 'primary' : offline ? 'warning' : 'negative'" size="26px" />
    </template>
    <div class="text-weight-bold">
      {{ offlineMode ? $t('Errors.OfflineMode.Title') : offline ? $t('Errors.ApiUnavailable.Title') : $t('Errors.ActionFailed.Title') }}
    </div>
    <div class="text-caption">
      <template v-if="offlineMode">{{ $t('Errors.OfflineMode.Body') }}</template>
      <template v-else-if="offline">
        {{ $t('Errors.Offline.Body') }}
      </template>
      <template v-else>{{ message }}</template>
    </div>
    <template v-slot:action>
      <q-btn v-if="offline || retryable" flat dense color="primary" icon="refresh" :label="$t('Common.Retry')" @click="$emit('retry')" />
      <q-btn v-if="!offline && $listeners.dismiss" flat dense round color="grey-7" icon="close" :aria-label="$t('Common.Close')" @click="$emit('dismiss')"><q-tooltip>{{ $t('Common.Close') }}</q-tooltip></q-btn>
    </template>
  </q-banner>
</template>

<script>
import { API_BASE } from '../../services/http';

export default {
  name: 'ApiErrorBanner',
  props: {
    message: { type: String, default: '' },
    retryable: { type: Boolean, default: true },
    offlineOnly: { type: Boolean, default: false },
    /**
     * Сторінка працює з офлайн-чергою (простій ЛІС, кур'єр): без зв'язку дії записуються в чергу пристрою, тож замість
     * помилки «API недоступне … дії не виконуються» показується стан офлайн-режиму.
     */
    offlineQueue: { type: Boolean, default: false }
  },
  computed: {
    offline () { return this.$store.state.laboratory.apiOffline; },
    offlineMode () { return this.offline && this.offlineQueue; },
    bannerClass () { return this.offlineMode ? 'api-error-banner--offline-mode' : this.offline ? 'api-error-banner--offline' : 'api-error-banner--error'; },
    apiBase () { return API_BASE; }
  }
};
</script>

<style lang="stylus" scoped>
.api-error-banner
  border 1px solid
  background #fff
.api-error-banner--offline
  border-color rgba(242, 192, 55, 0.8)
  background #fffbe6
.api-error-banner--offline-mode
  border-color rgba(25, 118, 210, 0.35)
  background #f3f8fd
.api-error-banner--error
  border-color rgba(208, 79, 69, 0.6)
  background #fdf2f2
</style>
