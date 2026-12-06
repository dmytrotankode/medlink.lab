<template>
  <div class="medlink-card q-pa-md q-mb-md" data-testid="verificationSettings">
    <div class="row items-center">
      <div class="section-title col">{{ $tr('Верифікація') }}</div>
      <q-btn v-if="!readonly" unelevated dense no-caps color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" :disable="!form || !dirty" data-testid="verificationSave" @click="save" />
    </div>
    <div v-if="form" class="q-gutter-y-sm">
      <div class="text-weight-medium">{{ $tr('Режим автоверифікації') }}</div>
      <q-option-group v-model="form.autoverifyMode" :options="modeOptions" type="radio" dense :disable="readonly" data-testid="verificationMode" />
      <div v-if="form.suspended" class="text-warning" data-testid="verificationSuspended">{{ $tr('Автоверифікацію призупинено: {0}', [form.suspendReason || '—']) }}</div>

      <div class="text-weight-medium q-pt-sm">{{ $tr('Групова верифікація') }}</div>
      <div class="row q-col-gutter-sm">
        <div class="col-12 col-md-6"><q-select v-model="form.abnormalInGroup" :options="groupOptions" emit-value map-options outlined dense :disable="readonly" :label="$tr('Відхилення від норми')" data-testid="verificationAbnormal" /></div>
        <div class="col-12 col-md-6"><q-select v-model="form.manualInGroup" :options="groupOptions" emit-value map-options outlined dense :disable="readonly" :label="$tr('Ручні значення')" data-testid="verificationManual" /></div>
      </div>
      <q-toggle v-model="form.cleanOrdersBulk" :disable="readonly" :label="$tr('Дозволити верифікацію кількох повністю чистих направлень однією дією')" data-testid="verificationCleanBulk" />

      <div class="text-weight-medium q-pt-sm">{{ $tr('Хто верифікує') }}</div>
      <q-toggle v-model="form.requireDoctorVerification" :disable="readonly" :label="$tr('Верифікує лише лікар-лаборант')" />
      <div class="row q-col-gutter-sm">
        <div class="col-12 col-md-6"><q-select v-model="form.selfPolicy" :options="allowOptions" emit-value map-options outlined dense :disable="readonly" :label="$tr('Самоверифікація (ввів і верифікував одна особа)')" /></div>
        <div class="col-12 col-md-6"><q-select v-model="form.ownCorrection" :options="allowOptions" emit-value map-options outlined dense :disable="readonly" :label="$tr('Виправлене значення приладу верифікує той, хто виправив')" /></div>
      </div>
    </div>

    <q-dialog v-model="reasonOpen" @keyup.enter="confirmReason">
      <q-card style="min-width: 420px" data-testid="verificationReasonDialog">
        <q-card-section class="text-subtitle1">{{ $tr('Причина зміни режиму') }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-input v-model="reason" outlined dense autofocus autogrow :label="$tr('Причина *')" data-testid="verificationReason" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!reason.trim()" :loading="saving" data-testid="verificationReasonSave" @click="confirmReason" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import api from '../../../services/verificationApi';

export default {
  name: 'VerificationSettings',
  props: { readonly: Boolean },
  data () {
    return { form: null, original: null, saving: false, reasonOpen: false, reason: '' };
  },
  computed: {
    modeOptions () {
      return [
        { value: 'OFF', label: _tr('Вимкнено — усе верифікує людина, без позначок') },
        { value: 'PRECHECK', label: _tr('Лише попередня перевірка — система позначає чисті результати, верифікує людина') },
        { value: 'FULL', label: _tr('За правилами — дозволені тести верифікуються автоматично') }
      ];
    },
    groupOptions () { return [{ value: 'CONFIRM', label: _tr('Групою з підтвердженням') }, { value: 'SINGLE', label: _tr('Лише поштучно') }]; },
    allowOptions () { return [{ value: 'ALLOW_MARKED', label: _tr('Дозволено з позначкою') }, { value: 'FORBID', label: _tr('Заборонено') }]; },
    dirty () { return !!this.form && JSON.stringify(this.form) !== this.original; }
  },
  created () { this.load(); },
  methods: {
    async load () {
      try {
        const s = await api.getVerificationSettings();
        this.form = s; this.original = JSON.stringify(s);
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося завантажити') }); }
    },
    save () {
      const before = JSON.parse(this.original || '{}');
      if (before.autoverifyMode !== this.form.autoverifyMode) { this.reason = ''; this.reasonOpen = true; return; }
      this.submit(null);
    },
    confirmReason () { if (this.reason.trim()) this.submit(this.reason.trim()); },
    async submit (reason) {
      this.saving = true;
      try {
        const s = await api.saveVerificationSettings({ ...this.form, reason });
        this.form = s; this.original = JSON.stringify(s); this.reasonOpen = false;
        this.$q.notify({ type: 'positive', message: _tr('Збережено') });
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти') }); } finally { this.saving = false; }
    }
  }
};
</script>
