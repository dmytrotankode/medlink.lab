<template>
  <div class="medlink-card q-pa-md q-mb-md" data-testid="criticalSettings">
    <div class="row items-center">
      <div class="section-title col">{{ $tr('Критичні значення') }}</div>
      <q-btn v-if="!readonly" unelevated dense no-caps color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" :disable="!form || !dirty" data-testid="criticalSave" @click="save" />
    </div>
    <div v-if="form" class="q-gutter-y-sm">
      <div class="text-weight-medium">{{ $tr('Режим сповіщення') }}</div>
      <q-option-group v-model="form.notifyMode" :options="modeOptions" type="radio" dense :disable="readonly" data-testid="criticalMode" />
      <div class="row q-col-gutter-sm">
        <div class="col-12 col-md-4"><q-input v-model.number="form.notifyMinutes" type="number" min="5" max="240" outlined dense :disable="readonly" :label="$tr('Строк запису сповіщення, хв')" data-testid="criticalMinutes" /></div>
        <div class="col-12 col-md-8"><q-select v-model="form.methods" :options="methodOptions" multiple emit-value map-options use-chips outlined dense :disable="readonly" :label="$tr('Дозволені способи сповіщення')" data-testid="criticalMethods" /></div>
      </div>
      <q-toggle v-model="form.notifyEnabled" :disable="readonly" :label="$tr('Автоматично сповіщати лікаря-ініціатора, без запису — ескалація завідувачу')" data-testid="criticalNotifyEnabled" />
      <q-toggle v-model="form.readbackRequired" :disable="readonly" :label="$tr('Для телефону лікар повторює значення (read-back)')" />
      <q-toggle v-model="form.phoneRequired" :disable="readonly" :label="$tr('Телефон обов\'язковий')" />
      <q-toggle v-model="form.requireDoctorComment" :disable="readonly" :label="$tr('Коментар лікаря при верифікації критичного')" />
    </div>

    <q-dialog v-model="reasonOpen" @keyup.enter="confirmReason">
      <q-card style="min-width: 420px">
        <q-card-section class="text-subtitle1">{{ $tr('Причина зміни режиму') }}</q-card-section>
        <q-card-section class="q-pt-none">
          <q-input v-model="reason" outlined dense autofocus autogrow :label="$tr('Причина *')" data-testid="criticalReason" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!reason.trim()" :loading="saving" data-testid="criticalReasonSave" @click="confirmReason" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import api from '../../../services/criticalApi';
import { criticalMethodOptions } from '../../../components/critical/criticalMethods';

export default {
  name: 'CriticalSettings',
  props: { readonly: Boolean },
  data () {
    return { form: null, original: null, saving: false, reasonOpen: false, reason: '' };
  },
  computed: {
    modeOptions () {
      return [
        { value: 'AFTER_WITHIN_N', label: _tr('Видати одразу, зафіксувати сповіщення протягом строку') },
        { value: 'BEFORE_VERIFY', label: _tr('Верифікація лише після запису сповіщення') },
        { value: 'OPTIONAL', label: _tr('Запис необов\'язковий, лише журнал') }
      ];
    },
    methodOptions () { return criticalMethodOptions(); },
    dirty () { return !!this.form && JSON.stringify(this.form) !== this.original; }
  },
  created () { this.load(); },
  methods: {
    async load () {
      try {
        const s = await api.getCriticalSettings();
        this.form = s; this.original = JSON.stringify(s);
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося завантажити') }); }
    },
    save () {
      const before = JSON.parse(this.original || '{}');
      if (before.notifyMode !== this.form.notifyMode) { this.reason = ''; this.reasonOpen = true; return; }
      this.submit(null);
    },
    confirmReason () { if (this.reason.trim()) this.submit(this.reason.trim()); },
    async submit (reason) {
      this.saving = true;
      try {
        const s = await api.saveCriticalSettings({ ...this.form, reason });
        this.form = s; this.original = JSON.stringify(s); this.reasonOpen = false;
        this.$q.notify({ type: 'positive', message: _tr('Збережено') });
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося зберегти') }); } finally { this.saving = false; }
    }
  }
};
</script>
