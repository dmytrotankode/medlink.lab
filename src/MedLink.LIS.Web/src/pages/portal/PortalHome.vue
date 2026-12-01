<template>
  <div class="portal-home" data-testid="portalHome">
    <div class="medlink-card q-pa-lg q-mt-md portal-login">
      <div class="text-center q-mb-md">
        <q-icon name="fas fa-user-circle" color="primary" size="56px" />
        <div class="text-h5 text-weight-bold q-mt-sm">{{ $t('Portal.Login.Title') }}</div>
      </div>
      <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadOptions" />

      <div v-if="unavailable" class="text-center text-grey-7 q-pa-md" data-testid="portalLoginUnavailable">{{ $t('Portal.Login.NotConfigured') }}</div>

      <template v-else-if="step === 'contact'">
        <q-input
          v-model.trim="contact"
          outlined
          autofocus
          :label="$t('Portal.Login.Contact')"
          :error="!!error"
          :error-message="error"
          data-testid="portalContact"
          @keyup.enter="requestCode"
        >
          <template v-slot:prepend><q-icon name="contact_phone" /></template>
        </q-input>
        <q-btn color="primary" size="lg" class="full-width q-mt-sm" :label="$t('Portal.Login.GetCode')" :loading="busy" :disable="!contact" data-testid="portalGetCode" @click="requestCode" />
      </template>

      <template v-else-if="step === 'code'">
        <div class="text-grey-8 q-mb-sm">{{ $t('Portal.Login.CodeSent', { recipient: sentTo }) }}</div>
        <q-input
          v-model.trim="code"
          outlined
          autofocus
          mask="######"
          inputmode="numeric"
          :label="$t('Portal.Login.Code')"
          :error="!!error"
          :error-message="error"
          data-testid="portalCode"
          @keyup.enter="verify"
        >
          <template v-slot:prepend><q-icon name="password" /></template>
        </q-input>
        <q-btn color="primary" size="lg" class="full-width q-mt-sm" :label="$t('Portal.Login.Enter')" :loading="busy" :disable="code.length !== 6" data-testid="portalVerify" @click="verify" />
        <div class="row justify-between q-mt-sm">
          <q-btn flat dense no-caps color="primary" :label="$t('Portal.Login.OtherContact')" @click="reset" />
          <q-btn flat dense no-caps color="primary" :disable="wait > 0" :label="wait > 0 ? $t('Portal.Login.ResendIn', { seconds: wait }) : $t('Portal.Login.Resend')" @click="requestCode" />
        </div>
      </template>

      <template v-else>
        <div class="text-grey-8 q-mb-sm">{{ $t('Portal.Login.ChoosePatient') }}</div>
        <q-list bordered separator class="rounded-borders">
          <q-item v-for="p in patients" :key="p.patientId" clickable :data-testid="'portalPatient-' + p.patientId" @click="enter(p)">
            <q-item-section avatar><q-avatar color="blue-1" text-color="primary" icon="person" /></q-item-section>
            <q-item-section>
              <q-item-label>{{ p.name }}</q-item-label>
              <q-item-label v-if="p.birthYear" caption>{{ p.birthYear }}</q-item-label>
            </q-item-section>
            <q-item-section side><q-icon name="chevron_right" /></q-item-section>
          </q-item>
        </q-list>
      </template>
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { rememberPortalAccess } from '../../services/portalAccess';

export default {
  name: 'PortalHome',
  mixins: [apiMixin],
  data () {
    return { step: 'contact', contact: '', code: '', sentTo: '', patients: [], error: '', busy: false, wait: 0, timer: null, options: null };
  },
  computed: {
    unavailable () { return this.options !== null && !this.options.email && !this.options.phone; }
  },
  created () { this.loadOptions(); },
  beforeDestroy () { this.stopTimer(); },
  methods: {
    async loadOptions () {
      const res = await this.callApi(() => this.$api.portalLoginOptions());
      if (res !== undefined) this.options = res || { email: false, phone: false };
    },
    errorText (e) {
      const data = e && e.response && e.response.data;
      return (data && (data.detail || data.title)) || this.$t('Portal.Login.Failed');
    },
    startTimer (seconds) {
      this.stopTimer();
      this.wait = seconds || 60;
      this.timer = setInterval(() => { this.wait -= 1; if (this.wait <= 0) this.stopTimer(); }, 1000);
    },
    stopTimer () { if (this.timer) clearInterval(this.timer); this.timer = null; if (this.wait < 0) this.wait = 0; },
    async requestCode () {
      if (!this.contact || this.busy) return;
      this.busy = true; this.error = '';
      try {
        const res = await this.$api.portalLoginCode(this.contact);
        this.sentTo = (res && res.recipient) || this.contact;
        this.step = 'code'; this.code = '';
        this.startTimer(res && res.resendAfterSeconds);
      } catch (e) { this.error = this.errorText(e); } finally { this.busy = false; }
    },
    async verify () {
      if (this.code.length !== 6 || this.busy) return;
      this.busy = true; this.error = '';
      try {
        const res = await this.$api.portalLoginVerify(this.contact, this.code);
        const patients = (res && res.patients) || [];
        patients.forEach(p => rememberPortalAccess(p.patientId, p.access));
        this.stopTimer();
        if (patients.length === 1) this.enter(patients[0]);
        else { this.patients = patients; this.step = 'patients'; }
      } catch (e) { this.error = this.errorText(e); } finally { this.busy = false; }
    },
    enter (p) { this.$router.push({ name: 'portal-orders', params: { patientId: p.patientId }, query: { access: p.access } }); },
    reset () { this.stopTimer(); this.wait = 0; this.step = 'contact'; this.code = ''; this.error = ''; }
  }
};
</script>

<style lang="stylus">
.portal-login
  max-width 440px
  margin-left auto
  margin-right auto
</style>
