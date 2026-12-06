<template>
  <q-dialog :value="value" no-backdrop-dismiss @input="$emit('input', $event)" @show="reset">
    <q-card style="min-width: 480px; max-width: 96vw" data-testid="regNumberChangeDialog" @keydown.native="onKey">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="edit" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Змінити номер') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section v-if="entry" class="q-gutter-y-sm">
        <q-input :value="entry.regNumber" outlined dense readonly :label="$tr('Поточний номер')" />
        <q-input ref="num" v-model="newNumber" outlined dense autofocus :label="$tr('Новий номер') + ' *'" data-testid="regNewNumber" @input="checkDebounced">
          <template v-slot:hint>
            <span v-if="check" :class="checkClass" data-testid="regNumberState">{{ checkText }}</span>
          </template>
        </q-input>
        <q-checkbox v-if="check && check.state === 'FREED' && check.reuseFreed !== 'NEVER'" v-model="confirmFreed" dense :label="$tr('Використати звільнений номер')" data-testid="regConfirmFreed" />
        <q-select v-model="reasonCode" outlined dense emit-value map-options :options="reasonOptions" :label="$tr('Причина') + ' *'" data-testid="regChangeReason" />
        <q-input v-model="reasonText" outlined dense :label="reasonCode === 'OTHER' ? $tr('Коментар') + ' *' : $tr('Коментар')" data-testid="regChangeComment" />
        <div v-if="error" class="text-negative" data-testid="regChangeError">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!canSave" data-testid="regChangeSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import regNumberApi from '../../services/regNumberApi';

/** Діалог «Змінити номер»: перевірка номера під час набору, причина зі списку (1–5 на клавіатурі), історія пишеться на сервері. */
export default {
  name: 'RegNumberChangeDialog',
  props: { value: Boolean, entry: { type: Object, default: null } },
  data () { return { newNumber: '', reasonCode: null, reasonText: '', reasons: [], check: null, confirmFreed: false, saving: false, error: '', timer: null }; },
  computed: {
    reasonOptions () { return this.reasons.filter(r => r.code !== 'DOWNTIME').map((r, i) => ({ label: `${i + 1}. ${r.name}`, value: r.code })); },
    canSave () {
      if (!this.newNumber || !this.reasonCode || (this.reasonCode === 'OTHER' && !this.reasonText)) return false;
      if (this.check && (this.check.state === 'TAKEN' || this.check.state === 'FORMAT')) return false;
      if (this.check && this.check.state === 'FREED' && !this.confirmFreed) return false;
      return true;
    },
    checkClass () { return { FREE: 'text-positive', TAKEN: 'text-negative', FORMAT: 'text-negative', FREED: 'text-orange-9' }[this.check.state]; },
    checkText () {
      const c = this.check;
      if (c.state === 'FREE') return _tr('вільний');
      if (c.state === 'TAKEN') return _tr('зайнятий: {0}', [[c.ownerOrderNumber, c.ownerPatientName].filter(Boolean).join(' ')]);
      if (c.state === 'FORMAT') return c.formatError;
      return _tr('звільнений {0} — використати?', [c.freedAt ? new Date(c.freedAt).toLocaleDateString('uk-UA') : '']);
    }
  },
  async created () { try { this.reasons = await regNumberApi.reasons(); } catch (e) { this.reasons = []; } },
  beforeDestroy () { clearTimeout(this.timer); },
  methods: {
    reset () { this.newNumber = ''; this.reasonCode = null; this.reasonText = ''; this.check = null; this.confirmFreed = false; this.error = ''; },
    onKey (e) {
      if (e.target && e.target.tagName === 'INPUT' && e.target.closest('[data-testid=regNewNumber]')) { if (e.key === 'Enter' && this.canSave) this.save(); return; }
      const n = Number(e.key);
      if (n >= 1 && n <= this.reasonOptions.length && e.target.tagName !== 'INPUT') this.reasonCode = this.reasonOptions[n - 1].value;
      if (e.key === 'Enter' && this.canSave) this.save();
    },
    checkDebounced () {
      clearTimeout(this.timer); this.check = null; this.confirmFreed = false;
      if (!this.newNumber) return;
      this.timer = setTimeout(async () => {
        try { this.check = await regNumberApi.checkNumber(this.entry.journalId, { number: this.newNumber, entryId: this.entry.id }); } catch (e) { this.check = null; }
      }, 300);
    },
    async save () {
      this.saving = true; this.error = '';
      try {
        const res = await regNumberApi.changeNumber(this.entry.id, { newNumber: this.newNumber, expectedNumber: this.entry.regNumber, reasonCode: this.reasonCode, reasonText: this.reasonText, confirmFreed: this.confirmFreed });
        this.$emit('saved', res);
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    }
  }
};
</script>
