<template>
  <q-page padding class="flex flex-center" data-testid="ehealthReturnPage">
    <div class="text-center" style="max-width: 460px">
      <q-spinner v-if="busy" size="40px" color="primary" />
      <q-icon v-else-if="ok" name="verified_user" size="44px" color="positive" />
      <q-icon v-else name="error_outline" size="44px" color="negative" />
      <div class="text-subtitle1 q-mt-md" data-testid="ehealthReturnText">{{ message }}</div>
      <q-btn v-if="!busy" class="q-mt-md" unelevated color="primary" :label="ok ? 'Продовжити' : 'До робочого столу'" data-testid="ehealthReturnBack" @click="back" />
    </div>
  </q-page>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { describeApiError } from '../../services/http';

export default {
  name: 'EhealthReturn',
  data () { return { busy: true, ok: false, message: 'Завершуємо вхід в ЄСОЗ…' }; },
  async created () {
    const q = this.$route.query || {};
    if (q.error || !q.code) {
      this.busy = false;
      this.message = q.error_description || (q.error ? _tr('ЄСОЗ відхилила вхід.') : _tr('ЄСОЗ не передала код авторизації. Повторіть вхід.'));
      return;
    }
    try {
      await this.$api.ehealthAuthCallback({ code: String(q.code) });
      this.ok = true;
      this.message = 'Вхід в ЄСОЗ виконано. Тепер можна підписувати й відправляти звіти.';
      this.$root.$emit('ehealth-status', { state: 'active' });
      this.closePopup();
    } catch (e) {
      this.message = describeApiError(e).message;
    } finally { this.busy = false; }
  },
  methods: {
    closePopup () {
      const opener = window.opener;
      if (!opener || opener.closed) { return false; }
      try { opener.postMessage({ type: 'ehealth-auth-complete' }, window.location.origin); } catch (e) { }
      setTimeout(() => { try { window.close(); } catch (e) { } }, 300);
      return true;
    },
    back () {
      const q = this.$route.query || {};
      let to = q.returnUrl && String(q.returnUrl).startsWith('/laboratory/') ? String(q.returnUrl) : '/laboratory/dashboard';
      try {
        const saved = sessionStorage.getItem('ehealthReturn');
        if (saved) { to = saved; sessionStorage.removeItem('ehealthReturn'); }
      } catch (e) { }
      this.$router.replace(to).catch(() => {});
    }
  }
};
</script>
